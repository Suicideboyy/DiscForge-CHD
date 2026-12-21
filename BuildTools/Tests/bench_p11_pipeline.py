#!/usr/bin/env python3
"""P1.1 BEFORE/AFTER pipeline benchmark (non-intrusive: sequential, BELOW_NORMAL priority).

Phases (each >=3 repetitions unless noted):
- extract_dict32_8mib: 7z extraction of the synthetic LZMA2 dict-32 fixture via --archive-test
- extract_batman_725mib: Batman 7z extraction via --archive-test (fails BEFORE the fix)
- convert_batman_iso_ps2perf: Batman ISO -> CHD conversion+verify via --run-queue-test
- cancel_dict128: cancel-during-extraction latency via --cancel-test (1 rep)
- strategies (opt-in --strategies, 1 rep): sequential extract+convert vs overlapped
  pre-extract-next/concurrent-convert wall time, the A/B comparison behind bench-strategies.json

Metrics per run: seconds, rc, bytes, integrityOk (pattern hash for dict32, size for Batman),
cpuSeconds (process-tree kernel+user time), peakWorkingSetBytes, peakTempBytes (destination
tree sampled at 4 Hz; the engine's internal staging temp is not directly observable).
JSON is written under versions/DEV/p11/ (ignored). Never touches sources; Delete=false.
Usage: python bench_p11_pipeline.py --phase before|after [--strategies] [--app PATH]
"""
from __future__ import annotations

import argparse
import ctypes
import hashlib
import json
import os
import shutil
import statistics
import subprocess
import sys
import threading
import time
from pathlib import Path

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[1]
OUT = REPO / "versions" / "DEV" / "p11"
BATMAN_7Z = Path(os.environ.get("CHDOPT_REAL_ARCHIVE", "real-archive.7z"))
BATMAN_ISO_DIR = OUT / "repro-before" / "batman-128m"
BELOW_NORMAL_PRIORITY_CLASS = 0x00000080

kernel32 = ctypes.WinDLL("kernel32", use_last_error=True)
psapi = ctypes.WinDLL("psapi", use_last_error=True)


class _FileTime(ctypes.Structure):
    _fields_ = [("dwLowDateTime", ctypes.c_ulong), ("dwHighDateTime", ctypes.c_ulong)]


class _Pwmc(ctypes.Structure):
    _fields_ = [("cb", ctypes.c_ulong), ("PageFaultCount", ctypes.c_ulong),
                ("PeakWorkingSetSize", ctypes.c_size_t), ("WorkingSetSize", ctypes.c_size_t),
                ("QuotaPeakPagedPoolUsage", ctypes.c_size_t), ("QuotaPagedPoolUsage", ctypes.c_size_t),
                ("QuotaPeakNonPagedPoolUsage", ctypes.c_size_t), ("QuotaNonPagedPoolUsage", ctypes.c_size_t),
                ("PageFileUsage", ctypes.c_size_t), ("PeakPageFileUsage", ctypes.c_size_t)]


def total_ram_bytes() -> int:
    class _MemStatus(ctypes.Structure):
        _fields_ = [("dwLength", ctypes.c_ulong), ("dwMemoryLoad", ctypes.c_ulong),
                    ("ullTotalPhys", ctypes.c_ulonglong), ("ullAvailPhys", ctypes.c_ulonglong),
                    ("ullTotalPageFile", ctypes.c_ulonglong), ("ullAvailPageFile", ctypes.c_ulonglong),
                    ("ullTotalVirtual", ctypes.c_ulonglong), ("ullAvailVirtual", ctypes.c_ulonglong),
                    ("ullAvailExtendedVirtual", ctypes.c_ulonglong)]
    status = _MemStatus()
    status.dwLength = ctypes.sizeof(status)
    if kernel32.GlobalMemoryStatusEx(ctypes.byref(status)):
        return int(status.ullTotalPhys)
    return 0


kernel32.GetProcessTimes.argtypes = [ctypes.c_void_p, ctypes.POINTER(_FileTime),
                                     ctypes.POINTER(_FileTime), ctypes.POINTER(_FileTime),
                                     ctypes.POINTER(_FileTime)]
kernel32.GetProcessTimes.restype = ctypes.c_bool
psapi.GetProcessMemoryInfo.argtypes = [ctypes.c_void_p, ctypes.POINTER(_Pwmc), ctypes.c_ulong]
psapi.GetProcessMemoryInfo.restype = ctypes.c_bool
kernel32.OpenProcess.argtypes = [ctypes.c_ulong, ctypes.c_bool, ctypes.c_ulong]
kernel32.OpenProcess.restype = ctypes.c_void_p
kernel32.CloseHandle.argtypes = [ctypes.c_void_p]
PROCESS_QUERY_INFORMATION = 0x0400
PROCESS_VM_READ = 0x0010


def _proc_cpu_seconds(handle) -> float:
    creation, exit_, kernel, user = (_FileTime() for _ in range(4))
    if not kernel32.GetProcessTimes(handle, ctypes.byref(creation), ctypes.byref(exit_),
                                    ctypes.byref(kernel), ctypes.byref(user)):
        return 0.0
    def to_s(ft):
        return ((ft.dwHighDateTime << 32) | ft.dwLowDateTime) / 10_000_000.0
    return to_s(kernel) + to_s(user)


def _proc_working_set(handle) -> int:
    counters = _Pwmc()
    counters.cb = ctypes.sizeof(counters)
    if psapi.GetProcessMemoryInfo(handle, ctypes.byref(counters), ctypes.sizeof(counters)):
        return int(counters.WorkingSetSize)
    return 0


class _ProcessEntry(ctypes.Structure):
    _fields_ = [("dwSize", ctypes.c_ulong), ("cntUsage", ctypes.c_ulong),
                ("th32ProcessID", ctypes.c_ulong), ("th32DefaultHeapID", ctypes.POINTER(ctypes.c_ulong)),
                ("th32ModuleID", ctypes.c_ulong), ("cntThreads", ctypes.c_ulong),
                ("th32ParentProcessID", ctypes.c_ulong), ("pcPriClassBase", ctypes.c_long),
                ("dwFlags", ctypes.c_ulong), ("szExeFile", ctypes.c_wchar * 260)]


kernel32.CreateToolhelp32Snapshot.argtypes = [ctypes.c_ulong, ctypes.c_ulong]
kernel32.CreateToolhelp32Snapshot.restype = ctypes.c_void_p
kernel32.Process32FirstW.argtypes = [ctypes.c_void_p, ctypes.POINTER(_ProcessEntry)]
kernel32.Process32FirstW.restype = ctypes.c_bool
kernel32.Process32NextW.argtypes = [ctypes.c_void_p, ctypes.POINTER(_ProcessEntry)]
kernel32.Process32NextW.restype = ctypes.c_bool


def _descendant_pids(root_pid: int) -> set:
    found = {root_pid}
    try:
        snapshot = kernel32.CreateToolhelp32Snapshot(0x00000002, 0)  # TH32CS_SNAPPROCESS
        if not snapshot or snapshot == ctypes.c_void_p(-1).value:
            return found
        entry = _ProcessEntry()
        entry.dwSize = ctypes.sizeof(entry)
        pairs = []
        ok = kernel32.Process32FirstW(snapshot, ctypes.byref(entry))
        while ok:
            pairs.append((entry.th32ProcessID, entry.th32ParentProcessID))
            ok = kernel32.Process32NextW(snapshot, ctypes.byref(entry))
        kernel32.CloseHandle(snapshot)
        changed = True
        while changed:
            changed = False
            for pid, parent in pairs:
                if parent in found and pid not in found:
                    found.add(pid)
                    changed = True
    except Exception:
        pass
    return found


def _tree_bytes(root: Path) -> int:
    total = 0
    for dirpath, _dirs, files in os.walk(root):
        for name in files:
            try:
                total += os.path.getsize(os.path.join(dirpath, name))
            except OSError:
                pass
    return total


def timed(args, env, watch_dir: Path | None = None, timeout=1200):
    start = time.perf_counter()
    kwargs = {}
    if os.name == "nt":
        kwargs["creationflags"] = BELOW_NORMAL_PRIORITY_CLASS
    proc = subprocess.Popen(args, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                            text=True, encoding="utf-8", errors="replace", env=env, **kwargs)
    peak_ws = 0
    peak_temp = 0
    cpu = 0.0
    stop = threading.Event()

    handles = {}

    def sample():
        nonlocal peak_ws, peak_temp, cpu
        while not stop.is_set():
            try:
                total_ws = 0
                total_cpu = 0.0
                for pid in _descendant_pids(proc.pid):
                    handle = handles.get(pid)
                    if handle is None:
                        handle = kernel32.OpenProcess(PROCESS_QUERY_INFORMATION | PROCESS_VM_READ, False, pid)
                        if handle:
                            handles[pid] = handle
                    if handle:
                        total_ws += _proc_working_set(handle)
                        total_cpu += _proc_cpu_seconds(handle)
                peak_ws = max(peak_ws, total_ws)
                cpu = max(cpu, total_cpu)
                if watch_dir is not None and watch_dir.is_dir():
                    peak_temp = max(peak_temp, _tree_bytes(watch_dir))
            except Exception:
                pass
            stop.wait(0.25)

    worker = threading.Thread(target=sample, daemon=True)
    worker.start()
    try:
        out, _ = proc.communicate(timeout=timeout)
    except subprocess.TimeoutExpired:
        # Kill the whole tree (launcher + app + chdman descendants), never just the root.
        subprocess.run(["taskkill.exe", "/PID", str(proc.pid), "/T", "/F"],
                       capture_output=True, timeout=20)
        try:
            proc.kill()
        except Exception:
            pass
        out, _ = proc.communicate(timeout=30)
    stop.set()
    worker.join(timeout=10)
    for handle in handles.values():
        try:
            kernel32.CloseHandle(handle)
        except Exception:
            pass
    return proc.returncode, time.perf_counter() - start, (out or "")[-1500:], {
        "cpuSeconds": round(cpu, 2), "peakWorkingSetBytes": peak_ws, "peakTempBytes": peak_temp}


def clean_dir(path: Path) -> None:
    if path.is_dir():
        shutil.rmtree(path, ignore_errors=True)
    path.mkdir(parents=True, exist_ok=True)


def summarize(rows):
    vals = [r["seconds"] for r in rows]
    return {"n": len(vals), "mean": round(statistics.mean(vals), 3),
            "min": round(min(vals), 3), "max": round(max(vals), 3),
            "stdev": round(statistics.pstdev(vals), 3) if len(vals) > 1 else 0.0}


def pattern_sha256(size: int, seed: int) -> str:
    block = bytes(((i >> 12) + seed * 31 + (i % 251)) & 0xFF for i in range(1 << 16))
    h = hashlib.sha256()
    full, rest = divmod(size, len(block))
    for _ in range(full):
        h.update(block)
    if rest:
        h.update(block[:rest])
    return h.hexdigest()


def file_sha256(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def host_facts(app: Path) -> dict:
    return {"app": str(app), "logicalProcessors": os.cpu_count(),
            "totalRamBytes": total_ram_bytes(),
            "priorityClass": "BELOW_NORMAL_PRIORITY_CLASS",
            "appliedLimit": "auto (RAM-proportional; see run log)"}


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--phase", required=True, choices=["before", "after"])
    ap.add_argument("--app", default=str(REPO / "versions" / "DEV.staging" / "application" / "DiscForge-CHD.exe"))
    ap.add_argument("--reps", type=int, default=3)
    ap.add_argument("--strategies", action="store_true",
                    help="also run the sequential-vs-overlap strategy comparison (1 rep)")
    args = ap.parse_args()
    app = Path(args.app)
    work = OUT / f"bench-{args.phase}-work"
    work.mkdir(parents=True, exist_ok=True)
    data_root = work / "data"
    data_root.mkdir(exist_ok=True)
    env = os.environ.copy()
    env["CHDOPT_DATA_ROOT"] = str(data_root)
    report = {"phase": args.phase, "reps": args.reps, **host_facts(app), "results": {}}

    fixture = HERE / "fixtures" / "p11" / "lzma2-dict32.7z"
    if fixture.is_file():
        rows = []
        expected = pattern_sha256(8 * 1024 * 1024, 3)
        for i in range(args.reps):
            dest = work / f"extract-dict32-{i}"
            clean_dir(dest)
            rc, secs, tail, metrics = timed([str(app), "--archive-test", str(fixture), str(dest)], env, watch_dir=dest, timeout=300)
            extracted = dest / "entry0.bin"
            ok = extracted.is_file() and file_sha256(extracted) == expected
            size = extracted.stat().st_size if extracted.is_file() else 0
            rows.append({"seconds": round(secs, 3), "rc": rc, "bytes": size, "integrityOk": ok, **metrics})
            print(f"extract-dict32 rep{i}: {secs:.2f}s rc={rc} bytes={size} ok={ok}", flush=True)
        report["results"]["extract_dict32_8mib"] = {**summarize(rows), "runs": rows}

    if BATMAN_7Z.is_file():
        rows = []
        for i in range(args.reps):
            dest = work / f"extract-batman-{i}"
            clean_dir(dest)
            rc, secs, tail, metrics = timed([str(app), "--archive-test", str(BATMAN_7Z), str(dest)], env, watch_dir=dest, timeout=900)
            size = sum(p.stat().st_size for p in dest.rglob("*") if p.is_file()) if dest.is_dir() else 0
            rows.append({"seconds": round(secs, 3), "rc": rc, "bytes": size,
                         "integrityOk": rc == 0 and size == 725123072, **metrics})
            print(f"extract-batman rep{i}: {secs:.2f}s rc={rc} bytes={size}", flush=True)
        report["results"]["extract_batman_725mib"] = {**summarize(rows), "runs": rows}

    iso = next(BATMAN_ISO_DIR.glob("*.iso"), None) if BATMAN_ISO_DIR.is_dir() else None
    if iso is not None:
        rows = []
        for i in range(args.reps):
            outdir = work / f"convert-batman-{i}" / "out"
            clean_dir(outdir)
            rc, secs, tail, metrics = timed(
                [str(app), "--run-queue-test", str(outdir), "ps2-performance", str(iso)], env, watch_dir=outdir, timeout=1200)
            chds = list(outdir.rglob("*.chd"))
            chd_bytes = chds[0].stat().st_size if chds else 0
            rows.append({"seconds": round(secs, 3), "rc": rc, "chdBytes": chd_bytes,
                         "integrityOk": rc == 0 and chd_bytes == 603992120, **metrics})
            print(f"convert-batman rep{i}: {secs:.2f}s rc={rc}", flush=True)
        report["results"]["convert_batman_iso_ps2perf"] = {**summarize(rows), "runs": rows}

    big = HERE / "fixtures" / "p11" / "lzma2-dict128.7z"
    if big.is_file():
        cancel_in = work / "cancel-input"
        cancel_in.mkdir(parents=True, exist_ok=True)
        staged = cancel_in / big.name
        if not staged.exists():
            staged.write_bytes(big.read_bytes())
        dest = work / "cancel-dict128"
        clean_dir(dest)
        rc, secs, tail, metrics = timed([str(app), "--cancel-test", str(cancel_in), str(dest), "PS2"], env, watch_dir=cancel_in / "temp", timeout=300)
        report["results"]["cancel_dict128_extract"] = {
            "runs": [{"seconds": round(secs, 3), "rc": rc, **metrics}],
            "note": "elapsed to exit after cancel request on first extraction progress"}
        print(f"cancel-dict128: {secs:.2f}s rc={rc}", flush=True)

    if args.strategies and BATMAN_7Z.is_file() and iso is not None:
        sequential = {}
        t0 = time.perf_counter()
        clean_dir(work / "strat-seq-ext")
        rc_e, secs_e, _, _ = timed([str(app), "--archive-test", str(BATMAN_7Z), str(work / "strat-seq-ext")], env, timeout=900)
        sequential["extract_s"] = round(secs_e, 2)
        sequential["extractRc"] = rc_e
        seq_ext = work / "strat-seq-ext"
        sequential["extractIntegrityOk"] = rc_e == 0 and sum(
            p.stat().st_size for p in seq_ext.rglob("*") if p.is_file()) == 725123072 if seq_ext.is_dir() else False
        outdir = work / "strat-seq-conv" / "out"
        clean_dir(outdir)
        rc_c, secs_c, _, _ = timed([str(app), "--run-queue-test", str(outdir), "ps2-performance", str(iso)], env, timeout=1200)
        sequential["convert_s"] = round(secs_c, 2)
        sequential["convertRc"] = rc_c
        seq_chds = list(outdir.rglob("*.chd"))
        sequential["convertIntegrityOk"] = rc_c == 0 and bool(seq_chds) and seq_chds[0].stat().st_size == 603992120
        sequential["wall_s"] = round(time.perf_counter() - t0, 2)
        print(f"strategy sequential: {sequential}", flush=True)

        t0 = time.perf_counter()
        creation = BELOW_NORMAL_PRIORITY_CLASS if os.name == "nt" else 0
        clean_dir(work / "strat-ovl-ext")
        pe = subprocess.Popen([str(app), "--archive-test", str(BATMAN_7Z), str(work / "strat-ovl-ext")],
                              stdout=subprocess.PIPE, stderr=subprocess.STDOUT, env=env, creationflags=creation)
        outdir2 = work / "strat-ovl-conv" / "out"
        clean_dir(outdir2)
        pc = subprocess.Popen([str(app), "--run-queue-test", str(outdir2), "ps2-performance", str(iso)],
                              stdout=subprocess.DEVNULL, stderr=subprocess.STDOUT, env=env, creationflags=creation)
        try:
            pe.communicate(timeout=1200)
        except subprocess.TimeoutExpired:
            subprocess.run(["taskkill.exe", "/PID", str(pe.pid), "/T", "/F"], capture_output=True, timeout=20)
            pe.communicate(timeout=30)
        extract_done_s = time.perf_counter() - t0
        try:
            pc.communicate(timeout=1200)
        except subprocess.TimeoutExpired:
            subprocess.run(["taskkill.exe", "/PID", str(pc.pid), "/T", "/F"], capture_output=True, timeout=20)
            pc.communicate(timeout=30)
        wall = time.perf_counter() - t0
        ovl_ext = work / "strat-ovl-ext"
        ovl_chds = list(outdir2.rglob("*.chd"))
        overlap = {"extract_s": round(extract_done_s, 2), "wall_s": round(wall, 2),
                   "extractRc": pe.returncode, "convertRc": pc.returncode,
                   "extractIntegrityOk": pe.returncode == 0 and ovl_ext.is_dir() and sum(
                       p.stat().st_size for p in ovl_ext.rglob("*") if p.is_file()) == 725123072,
                   "convertIntegrityOk": pc.returncode == 0 and bool(ovl_chds)
                   and ovl_chds[0].stat().st_size == 603992120}
        print(f"strategy overlap: {overlap}", flush=True)
        gain = round(100.0 * (sequential["wall_s"] - wall) / sequential["wall_s"], 1) if sequential["wall_s"] else 0.0
        report["strategies"] = {
            "A_sequential": sequential, "B_overlap": overlap, "overlapGainPct": gain,
            "note": "B approximates controlled pre-extraction (next entry extraction overlaps current conversion); "
                    "C (concurrent pipeline) was not adopted: CHDman already saturates all logical processors, "
                    "so additional CHDman processes would oversubscribe the global thread budget."}
        sdest = OUT / "bench-strategies.json"
        sdest.write_text(json.dumps({"phase": args.phase, **host_facts(app), "strategies": report["strategies"]}, indent=2), encoding="utf-8")
        print("STRATEGIES", sdest, flush=True)

    dest = OUT / f"bench-{args.phase}.json"
    dest.write_text(json.dumps(report, indent=2), encoding="utf-8")
    print("REPORT", dest)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
