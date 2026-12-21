#!/usr/bin/env python3
"""Benchmark and validate CHD v4 wrapper candidates against the current wrapper.

Uses deterministic synthetic CD, DVD and two-track BIN/CUE v5 inputs, measures
wall/CPU/peak working set, executable/CHD sizes, metadata and SHA-1/data integrity
plus chdman verify. Local-machine measurements only.
"""
from __future__ import annotations

import argparse
import ctypes
import ctypes.wintypes as wt
import hashlib
import json
import os
import random
import shutil
import statistics
import subprocess
import sys
import tempfile
import time
from pathlib import Path

REPO = Path(__file__).resolve().parents[2]
DEFAULT_CURRENT = REPO / "versions/DEV/chd-v4-candidates/current-wrapper.exe"
DEFAULT_AMD = REPO / "versions/DEV/chd-v4-candidates/chd-v4-amd-zen3.exe"
DEFAULT_GENERIC = REPO / "versions/DEV/chd-v4-candidates/chd-v4-x64.exe"
DEFAULT_CHDMAN = REPO / "fontes/tools/chdman-amd-zen3.exe"

PROCESS_QUERY_INFORMATION = 0x0400
PROCESS_VM_READ = 0x0010


class FILETIME(ctypes.Structure):
    _fields_ = [("dwLowDateTime", wt.DWORD), ("dwHighDateTime", wt.DWORD)]


class PROCESS_MEMORY_COUNTERS(ctypes.Structure):
    _fields_ = [
        ("cb", wt.DWORD), ("PageFaultCount", wt.DWORD),
        ("PeakWorkingSetSize", ctypes.c_size_t), ("WorkingSetSize", ctypes.c_size_t),
        ("QuotaPeakPagedPoolUsage", ctypes.c_size_t), ("QuotaPagedPoolUsage", ctypes.c_size_t),
        ("QuotaPeakNonPagedPoolUsage", ctypes.c_size_t), ("QuotaNonPagedPoolUsage", ctypes.c_size_t),
        ("PagefileUsage", ctypes.c_size_t), ("PeakPagefileUsage", ctypes.c_size_t),
    ]


def sha256(path: Path) -> str:
    h = hashlib.sha256()
    with Path(path).open("rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def run_measured(cmd: list[str], timeout: int = 300) -> dict:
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
    return {"returncode": p.returncode, "wall": wall, "cpu": cpu, "peak_bytes": peak, "output": text}


def write_sector(rng: random.Random, index: int) -> bytes:
    sync = b"\x00" + b"\xff" * 10 + b"\x00"
    header = bytes([0, (index // 75) % 60, index % 75, 2])
    sub = b"\x00\x00\x08\x00" * 2
    if index % 5 == 4:
        data = rng.randbytes(2048)
    else:
        data = (f"WRAPPER-CD-{index:06d}-".encode() * 160)[:2048]
    return sync + header + sub + data + b"\x00" * 280


def make_fixtures(base: Path, chdman: Path) -> dict:
    base.mkdir(parents=True, exist_ok=True)
    rng = random.Random(0x50A5C4D)
    cd_bin, cd_cue = base / "cd.bin", base / "cd.cue"
    with cd_bin.open("wb") as f:
        for i in range(2048):
            f.write(write_sector(rng, i))
    cd_cue.write_text('FILE "cd.bin" BINARY\r\n  TRACK 01 MODE2/2352\r\n    INDEX 01 00:00:00\r\n',
                      encoding="ascii", newline="")
    dvd_iso = base / "dvd.iso"
    with dvd_iso.open("wb") as f:
        for i in range(4096):
            if i % 4 == 3:
                f.write(rng.randbytes(2048))
            else:
                f.write((f"WRAPPER-DVD-{i:07d}-".encode() * 120)[:2048])
    multi_bin, multi_cue = base / "multi.bin", base / "multi.cue"
    with multi_bin.open("wb") as f:
        for i in range(600):
            f.write(write_sector(rng, i))
        for i in range(200):
            f.write(rng.randbytes(2352))
    multi_cue.write_text('FILE "multi.bin" BINARY\r\n  TRACK 01 MODE2/2352\r\n    INDEX 01 00:00:00\r\n'
                         '  TRACK 02 AUDIO\r\n    INDEX 01 00:08:00\r\n', encoding="ascii", newline="")
    media = {
        "cd": {"input": base / "cd.chd", "kind": "createcd", "args": [cd_cue]},
        "dvd": {"input": base / "dvd.chd", "kind": "createdvd", "args": [dvd_iso]},
        "multitrack": {"input": base / "multi.chd", "kind": "createcd", "args": [multi_cue]},
    }
    for name, item in media.items():
        if not item["input"].exists():
            cp = subprocess.run([str(chdman), item["kind"], "-i", str(item["args"][0]), "-o", str(item["input"]),
                                 "-hs", "2448" if name != "dvd" else "2048",
                                 "-c", "cdlz,cdzs,cdzl,cdfl" if name != "dvd" else "lzma,zstd,zlib,flac",
                                 "-np", "8"], capture_output=True, text=True, timeout=180)
            if cp.returncode != 0 or not item["input"].exists():
                raise RuntimeError(f"fixture CHD creation failed for {name}: {cp.returncode} {cp.stderr[-400:]}")
    return media


def info_value(chdman: Path, path: Path, key: str) -> str:
    cp = subprocess.run([str(chdman), "info", "-i", str(path)], capture_output=True, text=True,
                        encoding="utf-8", errors="replace", timeout=60)
    if cp.returncode != 0:
        return ""
    for line in cp.stdout.splitlines():
        if line.strip().lower().startswith(key.lower() + ":"):
            return line.split(":", 1)[1].strip()
    return ""


def verify_chd(chdman: Path, path: Path) -> tuple[bool, str]:
    cp = subprocess.run([str(chdman), "verify", "-i", str(path)], capture_output=True, text=True,
                        encoding="utf-8", errors="replace", timeout=120)
    return cp.returncode == 0, (cp.stdout + cp.stderr)[-300:]


def dump_meta(chdman: Path, path: Path, tag: str, index: int, out: Path) -> bytes | None:
    cp = subprocess.run([str(chdman), "dumpmeta", "-i", str(path), "-t", tag, "-ix", str(index),
                         "-o", str(out), "-f"], capture_output=True, text=True, timeout=30)
    return out.read_bytes() if cp.returncode == 0 and out.exists() else None


def binary_meta(path: Path) -> dict:
    flags = []
    if "amd-zen3" in path.name.lower():
        flags = ["-march=znver3", "-mtune=znver3"]
    elif "x64" in path.name.lower() or "generic" in path.name.lower():
        flags = ["-march=x86-64", "-mtune=generic"]
    return {"path": str(path), "bytes": path.stat().st_size, "sha256": sha256(path),
            "profile_flags": flags}


def environment_info() -> dict:
    info = {"os": sys.platform, "python": sys.version.split()[0], "logical_cpus": os.cpu_count()}
    try:
        import platform
        info["os"] = platform.platform()
        import winreg
        key = winreg.OpenKey(winreg.HKEY_LOCAL_MACHINE, r"HARDWARE\DESCRIPTION\System\CentralProcessor\0")
        info["cpu"] = winreg.QueryValueEx(key, "ProcessorNameString")[0].strip()
        winreg.CloseKey(key)
    except Exception:
        pass
    return info


def main() -> int:
    p = argparse.ArgumentParser()
    p.add_argument("--current", default=str(DEFAULT_CURRENT))
    p.add_argument("--amd", default=str(DEFAULT_AMD))
    p.add_argument("--generic", default=str(DEFAULT_GENERIC))
    p.add_argument("--chdman", default=str(DEFAULT_CHDMAN))
    p.add_argument("--runs", type=int, default=5)
    p.add_argument("--work-dir", default=None)
    p.add_argument("--json", default=None)
    p.add_argument("--keep", action="store_true")
    args = p.parse_args()
    binaries = [
        ("current", Path(args.current)),
        ("amd-zen3", Path(args.amd)),
        ("x64", Path(args.generic)),
    ]
    for label, path in binaries:
        if not path.is_file():
            print(f"Missing wrapper {label}: {path}", file=sys.stderr)
            return 2
    chdman = Path(args.chdman)
    if not chdman.is_file():
        print(f"Missing chdman: {chdman}", file=sys.stderr)
        return 2
    base = Path(args.work_dir) if args.work_dir else Path(tempfile.mkdtemp(prefix="discforge-v4-bench-"))
    if base.exists() and args.work_dir:
        out_root = base / "out"
        if out_root.exists():
            shutil.rmtree(out_root)
    base.mkdir(parents=True, exist_ok=True)
    media = make_fixtures(base / "fixtures", chdman)
    # Baseline metadata/checksums per media.
    baseline = {}
    for name, item in media.items():
        src = item["input"]
        meta_dir = base / "baseline" / name
        meta_dir.mkdir(parents=True, exist_ok=True)
        metas = {}
        if name == "cd":
            metas["CHT2-0"] = dump_meta(chdman, src, "CHT2", 0, meta_dir / "cht2-0.bin")
        elif name == "multitrack":
            metas["CHT2-0"] = dump_meta(chdman, src, "CHT2", 0, meta_dir / "cht2-0.bin")
            metas["CHT2-1"] = dump_meta(chdman, src, "CHT2", 1, meta_dir / "cht2-1.bin")
        baseline[name] = {
            "logical": info_value(chdman, src, "Logical size"),
            "sha1": info_value(chdman, src, "SHA1"),
            "data_sha1": info_value(chdman, src, "Data SHA1"),
            "metadata": metas,
            "input_sha256": sha256(src),
        }
    # Warm cache.
    for item in media.values():
        with item["input"].open("rb") as f:
            while f.read(1 << 20):
                pass
    results = {label: {"meta": binary_meta(path), "media": {name: [] for name in media}} for label, path in binaries}
    for run_idx in range(args.runs):
        offset = run_idx % len(binaries)
        for label, path in binaries[offset:] + binaries[:offset]:
            for name, item in media.items():
                out_dir = base / "out" / label / name
                out_dir.mkdir(parents=True, exist_ok=True)
                out = out_dir / "output.chd"
                if out.exists():
                    out.unlink()
                cp = run_measured([str(path), str(item["input"]), str(out)])
                row = {"run": run_idx + 1, "returncode": cp["returncode"], "wall": cp["wall"],
                       "cpu": cp["cpu"], "peak_bytes": cp["peak_bytes"], "integrity": False,
                       "chd_bytes": out.stat().st_size if out.exists() else 0}
                if cp["returncode"] == 0 and out.exists():
                    try:
                        with out.open("rb") as f:
                            header = f.read(16)
                        ok = int.from_bytes(header[12:16], "big") == 4
                        info_logical = info_value(chdman, out, "Logical size")
                        info_sha1 = info_value(chdman, out, "SHA1")
                        info_data = info_value(chdman, out, "Data SHA1")
                        verify_ok, _ = verify_chd(chdman, out)
                        meta_ok = True
                        for key, expected in baseline[name]["metadata"].items():
                            if expected is None:
                                continue
                            tag, idx = key.split("-")
                            actual = dump_meta(chdman, out, tag, int(idx), out_dir / f"{key}.bin")
                            meta_ok &= actual == expected
                        ok &= (info_logical == baseline[name]["logical"]
                               and info_sha1 == baseline[name]["sha1"]
                               and info_data == baseline[name]["data_sha1"]
                               and verify_ok and meta_ok)
                        row["integrity"] = bool(ok)
                        row["chd_sha256"] = sha256(out)
                        row["metadata_preserved"] = meta_ok
                        row["verify_ok"] = verify_ok
                    except Exception as exc:
                        row["error"] = str(exc)
                results[label]["media"][name].append(row)
                if not row["integrity"]:
                    print(f"FAIL {label}/{name} run {run_idx+1}: {row}")
        print(f"completed wrapper run {run_idx+1}/{args.runs}")
    # Summaries.
    summary = {}
    for label, path in binaries:
        summary[label] = {}
        for name in media:
            rows = results[label]["media"][name]
            walls = [r["wall"] for r in rows]
            cpus = [r["cpu"] for r in rows]
            peaks = [r["peak_bytes"] for r in rows]
            chd_sizes = [r["chd_bytes"] for r in rows]
            summary[label][name] = {
                "executable_bytes": path.stat().st_size,
                "wall_median_seconds": float(statistics.median(walls)),
                "wall_runs": walls,
                "cpu_median_seconds": float(statistics.median(cpus)),
                "cpu_runs": cpus,
                "peak_memory_bytes": int(statistics.median(peaks)),
                "chd_bytes": int(statistics.median(chd_sizes)),
                "chd_sha256_set": sorted(set(r.get("chd_sha256", "") for r in rows)),
                "integrity": all(r["integrity"] for r in rows),
            }
    report = {
        "environment": environment_info(),
        "runs": args.runs,
        "chdman": {"path": str(chdman), "sha256": sha256(chdman)},
        "fixtures": {name: {"input_sha256": baseline[name]["input_sha256"], "bytes": media[name]["input"].stat().st_size}
                     for name in media},
        "binaries": results,
        "summary": summary,
    }
    print("\n=== WRAPPER MEDIAN SUMMARY ===")
    for name in media:
        print(f"[{name}]")
        for label, _ in binaries:
            s = summary[label][name]
            print(f"{label:10} wall={s['wall_median_seconds']:.3f}s cpu={s['cpu_median_seconds']:.3f}s "
                  f"peak={s['peak_memory_bytes']/(1024*1024):.1f}MiB exe={s['executable_bytes']} "
                  f"chd={s['chd_bytes']} integrity={s['integrity']}")
    if args.json:
        Path(args.json).parent.mkdir(parents=True, exist_ok=True)
        Path(args.json).write_text(json.dumps(report, indent=2, ensure_ascii=False), encoding="utf-8")
        print("Report:", args.json)
    if not args.keep and not args.work_dir:
        shutil.rmtree(base, ignore_errors=True)
    else:
        print("Work dir:", base)
    bad = any(not summary[label][name]["integrity"] for label, _ in binaries for name in media)
    return 1 if bad else 0


if __name__ == "__main__":
    raise SystemExit(main())
