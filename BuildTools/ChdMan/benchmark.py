#!/usr/bin/env python3
"""Comparative benchmark for bundled and candidate chdman binaries.

Measures create (compression), verify and extract wall time, process CPU time,
peak working set, CHD size and data integrity on deterministic synthetic
CD/DVD fixtures. Results are local to this machine and must not be generalized
to other CPUs.
"""
from __future__ import annotations

import argparse
import ctypes
import ctypes.wintypes as wt
import hashlib
import json
import os
import platform
import random
import shutil
import statistics
import subprocess
import sys
import tempfile
import time
from pathlib import Path

REPO = Path(__file__).resolve().parents[2]
DEFAULT_A = REPO / "fontes/tools/chdman.exe"
DEFAULT_B = REPO / "versions/DEV/chdman-candidates/chdman-amd-zen3.exe"
DEFAULT_C = REPO / "versions/DEV/chdman-candidates/chdman-x64.exe"

PROCESS_QUERY_INFORMATION = 0x0400
PROCESS_VM_READ = 0x0010


class FILETIME(ctypes.Structure):
    _fields_ = [("dwLowDateTime", wt.DWORD), ("dwHighDateTime", wt.DWORD)]


class PROCESS_MEMORY_COUNTERS(ctypes.Structure):
    _fields_ = [
        ("cb", wt.DWORD),
        ("PageFaultCount", wt.DWORD),
        ("PeakWorkingSetSize", ctypes.c_size_t),
        ("WorkingSetSize", ctypes.c_size_t),
        ("QuotaPeakPagedPoolUsage", ctypes.c_size_t),
        ("QuotaPagedPoolUsage", ctypes.c_size_t),
        ("QuotaPeakNonPagedPoolUsage", ctypes.c_size_t),
        ("QuotaNonPagedPoolUsage", ctypes.c_size_t),
        ("PagefileUsage", ctypes.c_size_t),
        ("PeakPagefileUsage", ctypes.c_size_t),
    ]


def sha256(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def run_measured(cmd: list[str], timeout: int = 900) -> dict:
    """Run a process and return wall, user+kernel CPU and peak working set."""
    kernel32 = ctypes.windll.kernel32
    psapi = ctypes.windll.psapi
    kernel32.OpenProcess.argtypes = [wt.DWORD, wt.BOOL, wt.DWORD]
    kernel32.OpenProcess.restype = wt.HANDLE
    kernel32.GetProcessTimes.argtypes = [wt.HANDLE, ctypes.POINTER(FILETIME), ctypes.POINTER(FILETIME),
                                         ctypes.POINTER(FILETIME), ctypes.POINTER(FILETIME)]
    kernel32.GetProcessTimes.restype = wt.BOOL
    kernel32.CloseHandle.argtypes = [wt.HANDLE]
    psapi.GetProcessMemoryInfo.argtypes = [wt.HANDLE, ctypes.POINTER(PROCESS_MEMORY_COUNTERS), wt.DWORD]
    psapi.GetProcessMemoryInfo.restype = wt.BOOL

    start = time.perf_counter()
    p = subprocess.Popen(cmd, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
    handle = kernel32.OpenProcess(PROCESS_QUERY_INFORMATION | PROCESS_VM_READ, False, p.pid)
    try:
        out, _ = p.communicate(timeout=timeout)
    finally:
        wall = time.perf_counter() - start
    cpu = 0.0
    peak = 0
    if handle:
        try:
            creation, exit_t, kernel_t, user_t = FILETIME(), FILETIME(), FILETIME(), FILETIME()
            if kernel32.GetProcessTimes(handle, ctypes.byref(creation), ctypes.byref(exit_t),
                                        ctypes.byref(kernel_t), ctypes.byref(user_t)):
                def ft(v):
                    return ((v.dwHighDateTime << 32) | v.dwLowDateTime) / 1e7
                cpu = ft(kernel_t) + ft(user_t)
            mem = PROCESS_MEMORY_COUNTERS()
            mem.cb = ctypes.sizeof(mem)
            if psapi.GetProcessMemoryInfo(handle, ctypes.byref(mem), mem.cb):
                peak = int(mem.PeakWorkingSetSize)
        finally:
            kernel32.CloseHandle(handle)
    text = (out or b"").decode("utf-8", errors="replace")
    return {"returncode": p.returncode, "wall": wall, "cpu": cpu, "peak_bytes": peak,
            "output": text}


def make_raw_sector(index: int, rng: random.Random) -> bytes:
    sync = b"\x00" + b"\xff" * 10 + b"\x00"
    header = bytes([0, (index // 75) % 60, index % 75, 2])
    subheader = b"\x00\x00\x08\x00" * 2
    if index % 5 == 4:
        data = rng.randbytes(2048)
    else:
        data = (f"BENCH-CD-{index:07d}-".encode("ascii") * 160)[:2048]
    return sync + header + subheader + data + b"\x00" * 280


def make_fixtures(base: Path, cd_sectors: int, dvd_sectors: int) -> dict:
    base.mkdir(parents=True, exist_ok=True)
    cd_bin = base / "bench-cd.bin"
    cd_cue = base / "bench-cd.cue"
    dvd_iso = base / "bench-dvd.iso"
    if not (cd_bin.exists() and cd_cue.exists() and dvd_iso.exists()):
        rng = random.Random(0xB3C4D041)
        with cd_bin.open("wb") as f:
            for i in range(cd_sectors):
                f.write(make_raw_sector(i, rng))
        cd_cue.write_text(
            'FILE "bench-cd.bin" BINARY\r\n  TRACK 01 MODE2/2352\r\n    INDEX 01 00:00:00\r\n',
            encoding="ascii", newline="")
        with dvd_iso.open("wb") as f:
            for i in range(dvd_sectors):
                if i % 4 == 3:
                    f.write(rng.randbytes(2048))
                else:
                    f.write((f"BENCH-DVD-{i:07d}-".encode("ascii") * 120)[:2048])
    return {
        "cd_bin": cd_bin, "cd_cue": cd_cue, "dvd_iso": dvd_iso,
        "cd_bytes": cd_bin.stat().st_size, "dvd_bytes": dvd_iso.stat().st_size,
    }


def median(vals: list[float]) -> float:
    return float(statistics.median(vals)) if vals else 0.0


def environment_info() -> dict:
    info = {"os": platform.platform(), "python": sys.version.split()[0], "logical_cpus": os.cpu_count()}
    try:
        import winreg
        key = winreg.OpenKey(winreg.HKEY_LOCAL_MACHINE, r"HARDWARE\DESCRIPTION\System\CentralProcessor\0")
        info["cpu"] = winreg.QueryValueEx(key, "ProcessorNameString")[0].strip()
        winreg.CloseKey(key)
    except Exception:
        pass
    try:
        class MEMORYSTATUSEX(ctypes.Structure):
            _fields_ = [("dwLength", wt.DWORD), ("dwMemoryLoad", wt.DWORD),
                        ("ullTotalPhys", ctypes.c_ulonglong), ("ullAvailPhys", ctypes.c_ulonglong),
                        ("ullTotalPageFile", ctypes.c_ulonglong), ("ullAvailPageFile", ctypes.c_ulonglong),
                        ("ullTotalVirtual", ctypes.c_ulonglong), ("ullAvailVirtual", ctypes.c_ulonglong),
                        ("ullAvailExtendedVirtual", ctypes.c_ulonglong)]
        m = MEMORYSTATUSEX()
        m.dwLength = ctypes.sizeof(m)
        if ctypes.windll.kernel32.GlobalMemoryStatusEx(ctypes.byref(m)):
            info["ram_bytes"] = int(m.ullTotalPhys)
    except Exception:
        pass
    return info


def binary_version(exe: Path) -> str:
    cp = subprocess.run([str(exe), "-help"], capture_output=True, text=True, timeout=30,
                        encoding="utf-8", errors="replace")
    lines = (cp.stdout or cp.stderr or "").splitlines()
    return lines[0].strip() if lines else ""


def scenario_config(fx: dict, scenario: str, threads: int) -> dict:
    if scenario == "cd":
        return {
            "create_cmd": "createcd", "input": fx["cd_cue"], "source": fx["cd_bin"],
            "logical": fx["cd_bytes"], "hunk": "2448", "codecs": "cdlz,cdzs,cdzl,cdfl",
            "extract_cmd": "extractcd",
        }
    return {
        "create_cmd": "createdvd", "input": fx["dvd_iso"], "source": fx["dvd_iso"],
        "logical": fx["dvd_bytes"], "hunk": "2048", "codecs": "lzma,zstd,zlib,flac",
        "extract_cmd": "extractdvd",
    }


def run_iteration(exe: Path, label: str, scenario: str, cfg: dict, out_root: Path, threads: int, run_idx: int) -> dict:
    out = out_root / label / scenario
    out.mkdir(parents=True, exist_ok=True)
    chd = out / "output.chd"
    if scenario == "cd":
        extracted = out / "output.bin"
        cue_out = out / "output.cue"
        extract_extra = ["-o", str(cue_out), "-ob", str(extracted)]
    else:
        extracted = out / "output.iso"
        extract_extra = ["-o", str(extracted)]
    for p in (chd, extracted, out / "output.cue"):
        if p.exists():
            p.unlink()

    result = {"run": run_idx + 1, "create": None, "verify": None, "extract": None, "integrity": True}
    create_args = [str(exe), cfg["create_cmd"], "-i", str(cfg["input"]), "-o", str(chd),
                   "-hs", str(cfg["hunk"]), "-c", cfg["codecs"], "-np", str(threads)]
    cp = run_measured(create_args)
    cp["chd_bytes"] = chd.stat().st_size if chd.exists() else 0
    cp["integrity"] = cp["returncode"] == 0 and chd.exists()
    result["create"] = cp
    if not cp["integrity"]:
        result["integrity"] = False
        return result

    vp = run_measured([str(exe), "verify", "-i", str(chd)])
    vp["integrity"] = vp["returncode"] == 0 and "verification successful" in vp["output"].lower()
    result["verify"] = vp
    if not vp["integrity"]:
        result["integrity"] = False

    ep = run_measured([str(exe), cfg["extract_cmd"], "-i", str(chd)] + extract_extra)
    ep["integrity"] = (ep["returncode"] == 0 and extracted.exists()
                       and sha256(extracted) == sha256(cfg["source"]))
    result["extract"] = ep
    if not ep["integrity"]:
        result["integrity"] = False
    return result


def summarize(label: str, exe: Path, scenario: str, cfg: dict, rows: list[dict], threads: int) -> dict:
    create_rows = [r["create"] for r in rows if r["create"]]
    verify_rows = [r["verify"] for r in rows if r["verify"]]
    extract_rows = [r["extract"] for r in rows if r["extract"]]
    chd_sizes = [r["create"]["chd_bytes"] for r in rows if r["create"] and r["create"].get("integrity")]
    integrity = all(r["integrity"] for r in rows) and len(rows) > 0
    out = {
        "label": label, "path": str(exe), "exe_bytes": exe.stat().st_size, "exe_sha256": sha256(exe),
        "version": binary_version(exe), "logical_bytes": cfg["logical"], "hunk": cfg["hunk"],
        "codecs": cfg["codecs"], "threads": threads,
        "runs": len(rows), "integrity_all": integrity,
        "chd_bytes_median": int(median(chd_sizes)) if chd_sizes else 0,
        "chd_ratio_pct": (100.0 * median(chd_sizes) / cfg["logical"]) if chd_sizes and cfg["logical"] else 0.0,
        "operations": {},
        "raw_runs": rows,
    }
    for op, op_rows in (("create", create_rows), ("verify", verify_rows), ("extract", extract_rows)):
        walls = [r["wall"] for r in op_rows]
        cpus = [r["cpu"] for r in op_rows]
        peaks = [r["peak_bytes"] for r in op_rows]
        med_wall = median(walls)
        out["operations"][op] = {
            "wall_median": med_wall,
            "wall_runs": walls,
            "cpu_median": median(cpus),
            "cpu_runs": cpus,
            "peak_bytes_median": int(median(peaks)),
            "peak_bytes_runs": peaks,
            "mb_per_s_median": (cfg["logical"] / med_wall / 1_000_000.0) if med_wall > 0 else 0.0,
            "integrity": len(op_rows) == len(rows) and all(r["integrity"] for r in op_rows),
        }
    return out


def main() -> int:
    p = argparse.ArgumentParser()
    p.add_argument("--bin-a", default=str(DEFAULT_A))
    p.add_argument("--bin-b", default=str(DEFAULT_B))
    p.add_argument("--bin-c", default=str(DEFAULT_C))
    p.add_argument("--runs", type=int, default=5)
    p.add_argument("--threads", type=int, default=16)
    p.add_argument("--cd-sectors", type=int, default=13600)
    p.add_argument("--dvd-sectors", type=int, default=32768)
    p.add_argument("--work-dir", default=None)
    p.add_argument("--keep", action="store_true")
    p.add_argument("--json", default=None)
    args = p.parse_args()

    base = Path(args.work_dir) if args.work_dir else Path(tempfile.mkdtemp(prefix="discforge-chdman-bench-"))
    if base.exists() and args.work_dir:
        out_root = base / "bench-out"
        if out_root.exists():
            shutil.rmtree(out_root)
    base.mkdir(parents=True, exist_ok=True)
    fx = make_fixtures(base / "fixtures", args.cd_sectors, args.dvd_sectors)
    print(f"Fixtures: CD={fx['cd_bytes']} bytes ({args.cd_sectors} sectors), "
          f"DVD={fx['dvd_bytes']} bytes ({args.dvd_sectors} sectors)")

    # Warm OS file cache for the fixture data before measuring.
    for path in (fx["cd_bin"], fx["cd_cue"], fx["dvd_iso"]):
        with path.open("rb") as f:
            while f.read(1 << 20):
                pass

    binaries = [("A_bundled", Path(args.bin_a)), ("B_amd_zen3", Path(args.bin_b)), ("C_x64", Path(args.bin_c))]
    for label, exe in binaries:
        if not exe.is_file():
            print(f"Missing binary: {exe}", file=sys.stderr)
            return 2

    configs = {sc: scenario_config(fx, sc, args.threads) for sc in ("cd", "dvd")}
    rows: dict[str, dict[str, list[dict]]] = {label: {sc: [] for sc in configs} for label, _ in binaries}
    out_root = base / "bench-out"
    # Interleave binaries and rotate order each run to reduce cache/thermal bias.
    for sc in ("cd", "dvd"):
        cfg = configs[sc]
        for run_idx in range(args.runs):
            offset = run_idx % len(binaries)
            order = binaries[offset:] + binaries[:offset]
            for label, exe in order:
                r = run_iteration(exe, label, sc, cfg, out_root, args.threads, run_idx)
                rows[label][sc].append(r)
                if not r["integrity"]:
                    print(f"FAIL {label}/{sc} run {run_idx+1}: "
                          f"{r['create']['returncode'] if r['create'] else 'missing'}")
            print(f"completed {sc} run {run_idx + 1}/{args.runs}")

    report = {
        "environment": environment_info(),
        "parameters": {
            "runs": args.runs, "threads": args.threads, "cd_sectors": args.cd_sectors,
            "dvd_sectors": args.dvd_sectors, "cd_logical_bytes": fx["cd_bytes"],
            "dvd_logical_bytes": fx["dvd_bytes"],
            "fixture_sha256": {"cd": sha256(fx["cd_bin"]), "dvd": sha256(fx["dvd_iso"])},
            "notes": "wall time includes process startup; CPU is user+kernel of chdman process; "
                     "peak RAM is PeakWorkingSetSize; MB/s uses logical input bytes / median wall seconds.",
        },
        "binaries": {},
        "summary": {sc: {} for sc in configs},
    }
    for label, exe in binaries:
        report["binaries"][label] = {"path": str(exe), "bytes": exe.stat().st_size,
                                     "sha256": sha256(exe), "version": binary_version(exe),
                                     "scenarios": {}}
        for sc, cfg in configs.items():
            s = summarize(label, exe, sc, cfg, rows[label][sc], args.threads)
            report["binaries"][label]["scenarios"][sc] = s
            report["summary"][sc][label] = {
                "create_wall_s": s["operations"]["create"]["wall_median"],
                "verify_wall_s": s["operations"]["verify"]["wall_median"],
                "extract_wall_s": s["operations"]["extract"]["wall_median"],
                "create_cpu_s": s["operations"]["create"]["cpu_median"],
                "verify_cpu_s": s["operations"]["verify"]["cpu_median"],
                "extract_cpu_s": s["operations"]["extract"]["cpu_median"],
                "create_peak_mib": s["operations"]["create"]["peak_bytes_median"] / (1024 * 1024),
                "verify_peak_mib": s["operations"]["verify"]["peak_bytes_median"] / (1024 * 1024),
                "extract_peak_mib": s["operations"]["extract"]["peak_bytes_median"] / (1024 * 1024),
                "create_mb_s": s["operations"]["create"]["mb_per_s_median"],
                "verify_mb_s": s["operations"]["verify"]["mb_per_s_median"],
                "extract_mb_s": s["operations"]["extract"]["mb_per_s_median"],
                "chd_bytes": s["chd_bytes_median"],
                "chd_ratio_pct": s["chd_ratio_pct"],
                "integrity": s["integrity_all"],
                "exe_bytes": s["exe_bytes"],
                "exe_sha256": s["exe_sha256"],
                "version": s["version"],
            }

    print("\n=== MEDIAN SUMMARY (create / verify / extract wall time) ===")
    for sc in ("cd", "dvd"):
        print(f"[{sc}]")
        for label, _ in binaries:
            s = report["summary"][sc][label]
            print(f"{label:12} create={s['create_wall_s']:.3f}s ({s['create_mb_s']:.1f} MB/s) "
                  f"verify={s['verify_wall_s']:.3f}s ({s['verify_mb_s']:.1f} MB/s) "
                  f"extract={s['extract_wall_s']:.3f}s ({s['extract_mb_s']:.1f} MB/s) "
                  f"CPU={s['create_cpu_s']:.2f}/{s['verify_cpu_s']:.2f}/{s['extract_cpu_s']:.2f}s "
                  f"peakRAM={s['create_peak_mib']:.1f}/{s['verify_peak_mib']:.1f}/{s['extract_peak_mib']:.1f}MiB "
                  f"CHD={s['chd_bytes']} ({s['chd_ratio_pct']:.2f}%) integrity={s['integrity']}")
    if args.json:
        Path(args.json).parent.mkdir(parents=True, exist_ok=True)
        Path(args.json).write_text(json.dumps(report, indent=2, ensure_ascii=False), encoding="utf-8")
        print("Report:", args.json)
    if not args.keep and not args.work_dir:
        shutil.rmtree(base, ignore_errors=True)
    else:
        print("Work dir:", base)
    bad = any(not report["summary"][sc][lab]["integrity"] for sc in configs for lab, _ in binaries)
    return 1 if bad else 0


if __name__ == "__main__":
    raise SystemExit(main())
