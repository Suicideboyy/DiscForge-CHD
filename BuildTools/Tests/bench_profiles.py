#!/usr/bin/env python3
"""P1.0 real-tool benchmarks for the six DiscForge CHD conversion profiles.

Uses the pinned integrated chdman / chd-v4 binaries, synthetic deterministic
fixtures, the application's centralized profile catalog, below-normal process
priority and sequential execution (parallelism=1). Measures encode, extraction
and verification time, final size, compression ratio, CPU time and peak memory.
Also evaluates alternate hunks for the smallest-size profiles.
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
import tempfile
import time
from ctypes import wintypes
from pathlib import Path

REPO = Path(__file__).resolve().parents[2]
CHDMAN_SHA = "284a40208b1f46f5b25d963d5119bb051848baa803aa95fc678e9ec5d2b4dc54"
WRAPPER_SHA = "8e11a69929a8e833f632d1959b1aae1d2cfcc1d9c4c181473bfd7f2ede6458b0"
BELOW_NORMAL_PRIORITY_CLASS = 0x00004000

kernel32 = ctypes.WinDLL("kernel32", use_last_error=True)
psapi = ctypes.WinDLL("psapi", use_last_error=True)


class FILETIME(ctypes.Structure):
    _fields_ = [("dwLowDateTime", wintypes.DWORD), ("dwHighDateTime", wintypes.DWORD)]


class PROCESS_MEMORY_COUNTERS(ctypes.Structure):
    _fields_ = [
        ("cb", wintypes.DWORD),
        ("PageFaultCount", wintypes.DWORD),
        ("PeakWorkingSetSize", ctypes.c_size_t),
        ("WorkingSetSize", ctypes.c_size_t),
        ("QuotaPeakPagedPoolUsage", ctypes.c_size_t),
        ("QuotaPagedPoolUsage", ctypes.c_size_t),
        ("QuotaPeakNonPagedPoolUsage", ctypes.c_size_t),
        ("QuotaNonPagedPoolUsage", ctypes.c_size_t),
        ("PagefileUsage", ctypes.c_size_t),
        ("PeakPagefileUsage", ctypes.c_size_t),
    ]


kernel32.GetProcessTimes.argtypes = [wintypes.HANDLE, ctypes.POINTER(FILETIME),
                                     ctypes.POINTER(FILETIME), ctypes.POINTER(FILETIME),
                                     ctypes.POINTER(FILETIME)]
kernel32.GetProcessTimes.restype = wintypes.BOOL
psapi.GetProcessMemoryInfo.argtypes = [wintypes.HANDLE,
                                       ctypes.POINTER(PROCESS_MEMORY_COUNTERS), wintypes.DWORD]
psapi.GetProcessMemoryInfo.restype = wintypes.BOOL


def sha256(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def _ft(ft: FILETIME) -> int:
    return (ft.dwHighDateTime << 32) | ft.dwLowDateTime


def _process_usage(proc_handle, started_filetime: int) -> tuple[float, float, float]:
    creation, exit_, kernel, user = FILETIME(), FILETIME(), FILETIME(), FILETIME()
    cpu = 0.0
    if kernel32.GetProcessTimes(proc_handle, ctypes.byref(creation), ctypes.byref(exit_),
                                ctypes.byref(kernel), ctypes.byref(user)):
        # 100 ns units, per process (no children for chdman runs here).
        cpu = (_ft(kernel) + _ft(user) - started_filetime) / 1e7
    pmc = PROCESS_MEMORY_COUNTERS()
    pmc.cb = ctypes.sizeof(PROCESS_MEMORY_COUNTERS)
    peak = 0.0
    if psapi.GetProcessMemoryInfo(proc_handle, ctypes.byref(pmc), pmc.cb):
        peak = pmc.PeakWorkingSetSize / (1024.0 * 1024.0)
    return max(0.0, cpu), peak, 0.0


def _communicate_or_kill(proc: subprocess.Popen, timeout: int):
    try:
        return proc.communicate(timeout=timeout)
    except subprocess.TimeoutExpired:
        try:
            subprocess.run(["taskkill.exe", "/PID", str(proc.pid), "/T", "/F"],
                           capture_output=True, timeout=20)
        except Exception:
            try:
                proc.kill()
            except Exception:
                pass
        try:
            return proc.communicate(timeout=10)
        except Exception:
            return b"", b""


def run_timed(cmd: list[str], timeout: int = 300) -> dict:
    start = time.perf_counter()
    proc = subprocess.Popen(cmd, stdout=subprocess.PIPE, stderr=subprocess.PIPE,
                            creationflags=BELOW_NORMAL_PRIORITY_CLASS)
    out, err = _communicate_or_kill(proc, timeout)
    wall = time.perf_counter() - start
    cpu_s, peak_mb, _ = _process_usage(proc._handle, 0)
    # GetProcessTimes returns times since boot for exited process; use wall/CPU from
    # psutil-free fallback: Windows exposes total process time only while handle open,
    # tracked separately below before close.
    return {"rc": proc.returncode, "wall": wall, "stdout": out.decode("utf-8", "replace"),
            "stderr": err.decode("utf-8", "replace"), "peak_mb": peak_mb, "cpu": cpu_s}


def run_measured(cmd: list[str], timeout: int = 300) -> dict:
    start = time.perf_counter()
    proc = subprocess.Popen(cmd, stdout=subprocess.PIPE, stderr=subprocess.PIPE,
                            creationflags=BELOW_NORMAL_PRIORITY_CLASS)
    out, err = _communicate_or_kill(proc, timeout)
    wall = time.perf_counter() - start
    kernel, user = FILETIME(), FILETIME()
    creation, exit_ = FILETIME(), FILETIME()
    cpu_user = cpu_kernel = 0.0
    if kernel32.GetProcessTimes(proc._handle, ctypes.byref(creation), ctypes.byref(exit_),
                                ctypes.byref(kernel), ctypes.byref(user)):
        cpu_kernel = _ft(kernel) / 1e7
        cpu_user = _ft(user) / 1e7
    pmc = PROCESS_MEMORY_COUNTERS()
    pmc.cb = ctypes.sizeof(PROCESS_MEMORY_COUNTERS)
    peak = 0.0
    if psapi.GetProcessMemoryInfo(proc._handle, ctypes.byref(pmc), pmc.cb):
        peak = pmc.PeakWorkingSetSize / (1024.0 * 1024.0)
    try:
        proc._handle.Close()
    except Exception:
        pass
    return {
        "rc": proc.returncode, "wall": wall,
        "stdout": out.decode("utf-8", "replace"), "stderr": err.decode("utf-8", "replace"),
        "cpu_user": max(0.0, cpu_user), "cpu_kernel": max(0.0, cpu_kernel),
        "cpu_total": max(0.0, cpu_user + cpu_kernel), "peak_mb": peak,
    }


def make_cd_fixture(path: Path, sectors: int = 900) -> Path:
    data = bytearray()
    for lba in range(sectors):
        sector = bytearray(2352)
        sector[1:11] = b"\xff" * 10
        sector[12:14] = bytes([lba // (75 * 60), (lba // 75) % 60])
        sector[14] = lba % 75
        sector[15] = 2
        if lba < 75:
            payload = f"DISCFORGE P1.0 BENCHMARK SECTOR {lba:04d} ".encode() * 60
            sector[24:24 + min(2048, len(payload))] = payload[:2048]
        else:
            payload = bytes(((lba * 17 + i * 7) & 0x7F) + (i % 13) for i in range(2048))
            sector[24:24 + 2048] = payload
        data += sector
    path.write_bytes(bytes(data))
    cue = path.with_suffix(".cue")
    cue.write_text(f'FILE "{path.name}" BINARY\r\n  TRACK 01 MODE2/2352\r\n    INDEX 01 00:00:00\r\n',
                   encoding="ascii", newline="")
    return cue


def make_dvd_fixture(path: Path, size_bytes: int = 3 * 1024 * 1024) -> Path:
    block = bytearray()
    for i in range(2048):
        block.append(((i * 31) ^ (i >> 3)) & 0x7F if i % 5 else 0x41)
    repeated = bytes(block)
    count = size_bytes // 2048
    with path.open("wb") as f:
        for i in range(count):
            if i % 64 == 0:
                f.write(repeated[:2048])
            else:
                f.write((bytes([(i * 13) & 0xFF]) * 16 + repeated[16:])[:2048])
    return path


def get_profiles(app: Path, work: Path) -> list[dict]:
    out = work / "catalog.json"
    env = os.environ.copy()
    env["CHDOPT_DATA_ROOT"] = str(work / "catalog-data")
    env["CHDOPT_TEST_CACHE"] = str(work / "catalog-cache")
    cp = subprocess.run([str(app), "--p10-test", "profiles", str(out)], env=env,
                        capture_output=True, text=True, timeout=120)
    if cp.returncode != 0 or not out.is_file():
        raise RuntimeError(f"profile catalog query failed rc={cp.returncode} {cp.stderr[-300:]}")
    data = json.loads(out.read_text(encoding="utf-8"))
    if not data.get("passed"):
        raise RuntimeError(f"profile catalog self-test failed: {data.get('detail')}")
    return data["profiles"]


def variant_plan(profiles: list[dict]) -> list[dict]:
    plan = []
    by_id = {p["id"]: p for p in profiles}
    for pid, media in [
        ("ps1-performance", "cd"), ("ps1-smallest", "cd"),
        ("ps2-performance", "cd"), ("ps2-performance", "dvd"),
        ("ps2-smallest", "cd"), ("ps2-smallest", "dvd"),
        ("legacy-v4", "cd"), ("legacy-v4", "dvd"),
        ("manual", "cd"), ("manual", "dvd"),
    ]:
        profile = by_id[pid]
        eff = profile.get("effectiveCd" if media == "cd" else "effectiveDvd")
        if not eff:
            continue
        plan.append({"profile": profile["name"], "profileId": pid, "media": media,
                     "command": eff["command"], "chdVersion": eff["chdVersion"],
                     "codecs": eff["codecs"], "hunk": eff["hunk"],
                     "usesWrapper": eff.get("usesWrapper", False)})
    return plan


def measure_variant(plan: dict, chdman: Path, wrapper: Path, fixtures: Path,
                    work: Path, runs: int, threads: int) -> dict:
    media = plan["media"]
    original = fixtures / ("cd.bin" if media == "cd" else "dvd.iso")
    input_arg = fixtures / ("cd.cue" if media == "cd" else "dvd.iso")
    original_bytes = original.stat().st_size
    samples = []
    final_out = None
    last_runs = []
    for index in range(runs):
        out_dir = work / "runs" / f"{plan['profileId']}-{media}-{index}"
        if out_dir.exists():
            shutil.rmtree(out_dir)
        out_dir.mkdir(parents=True)
        v5 = out_dir / "encoded.chd"
        cmd = [str(chdman), plan["command"], "-i", str(input_arg), "-o", str(v5),
               "-hs", str(plan["hunk"]), "-c", plan["codecs"], "-np", str(threads)]
        enc = run_measured(cmd)
        if enc["rc"] != 0 or not v5.is_file():
            raise RuntimeError(f"encode failed {plan['profileId']}/{media}: {enc['stderr'][-400:]}")
        wrapper_metrics = None
        final = v5
        if plan["usesWrapper"]:
            wrapped = out_dir / "wrapped-v4.chd"
            w = run_measured([str(wrapper), str(v5), str(wrapped)])
            if w["rc"] != 0 or not wrapped.is_file():
                raise RuntimeError(f"wrapper failed {plan['profileId']}/{media}: {w['stderr'][-400:]}")
            wrapper_metrics = w
            final = wrapped
        run_dir = out_dir / "final"
        final_bytes = final.stat().st_size
        verify = run_measured([str(chdman), "verify", "-i", str(final)])
        if verify["rc"] != 0:
            raise RuntimeError(f"verify failed {plan['profileId']}/{media}: {verify['stderr'][-400:]}")
        # Extract and compare hashes to prove integrity.
        if media == "cd":
            ex_cue, ex_bin = out_dir / "verify.cue", out_dir / "verify.bin"
            ext = run_measured([str(chdman), "extractcd", "-i", str(final), "-o", str(ex_cue),
                                "-ob", str(ex_bin)])
            if ext["rc"] != 0 or not ex_bin.is_file() or sha256(ex_bin) != sha256(original):
                raise RuntimeError(f"CD extract/hash mismatch {plan['profileId']}")
        else:
            ex_iso = out_dir / "verify.iso"
            ext = run_measured([str(chdman), "extractdvd", "-i", str(final), "-o", str(ex_iso)])
            if ext["rc"] != 0 or not ex_iso.is_file() or sha256(ex_iso) != sha256(original):
                raise RuntimeError(f"DVD extract/hash mismatch {plan['profileId']}")
        info = run_measured([str(chdman), "info", "-i", str(final)])
        version = int.from_bytes(final.read_bytes()[12:16], "big")
        if version != plan["chdVersion"]:
            raise RuntimeError(f"version mismatch {plan['profileId']} {version} != {plan['chdVersion']}")
        entry = {
            "encode_seconds": round(enc["wall"], 4),
            "wrapper_seconds": round(wrapper_metrics["wall"], 4) if wrapper_metrics else 0.0,
            "verify_seconds": round(verify["wall"], 4),
            "extract_seconds": round(ext["wall"], 4),
            "final_bytes": final_bytes,
            "original_bytes": original_bytes,
            "compression_ratio": round(final_bytes / original_bytes, 5),
            "size_reduction_percent": round((1.0 - final_bytes / original_bytes) * 100.0, 2),
            "cpu_user_seconds": round(enc["cpu_user"] + (wrapper_metrics["cpu_user"] if wrapper_metrics else 0.0), 4),
            "cpu_kernel_seconds": round(enc["cpu_kernel"] + (wrapper_metrics["cpu_kernel"] if wrapper_metrics else 0.0), 4),
            "cpu_total_seconds": round(enc["cpu_total"] + (wrapper_metrics["cpu_total"] if wrapper_metrics else 0.0), 4),
            "peak_working_set_mb": round(max(enc["peak_mb"], wrapper_metrics["peak_mb"] if wrapper_metrics else 0.0), 2),
            "chd_version": version,
            "hunk_size_reported": _info_number(info["stdout"], "Hunk Size"),
            "integrity": True,
        }
        samples.append(entry)
        final_out = final
        last_runs.append(str(out_dir))
    median = {}
    for key in ("encode_seconds", "wrapper_seconds", "verify_seconds", "extract_seconds",
                "final_bytes", "compression_ratio", "size_reduction_percent",
                "cpu_user_seconds", "cpu_kernel_seconds", "cpu_total_seconds",
                "peak_working_set_mb"):
        median[key] = round(statistics.median([s[key] for s in samples]), 4)
    return {
        **plan,
        "threads": threads,
        "runs": runs,
        "median": median,
        "samples": samples,
        "integrity": all(s["integrity"] for s in samples),
    }


def _info_number(text: str, key: str) -> int:
    for line in text.splitlines():
        s = line.strip()
        if s.lower().startswith(key.lower() + ":"):
            digits = "".join(ch for ch in s.split(":", 1)[1] if ch.isdigit())
            return int(digits) if digits else 0
    return 0


def evaluate_alternate_hunks(plans: list[dict], chdman: Path, fixtures: Path,
                             work: Path, threads: int) -> list[dict]:
    results = []
    targets = [
        ("ps1-smallest", "cd", [2448, 9792, 19584]),
        ("ps2-smallest", "cd", [2448, 9792, 19584]),
        ("ps2-smallest", "dvd", [2048, 4096, 8192]),
    ]
    by_key = {(p["profileId"], p["media"]): p for p in plans}
    for pid, media, hunks in targets:
        base = by_key.get((pid, media))
        if not base:
            continue
        rows = []
        for hunk in hunks:
            out_dir = work / "hunk-eval" / f"{pid}-{media}-{hunk}"
            if out_dir.exists():
                shutil.rmtree(out_dir)
            out_dir.mkdir(parents=True)
            out = out_dir / "out.chd"
            cmd = [str(chdman), base["command"], "-i", str(fixtures / ("cd.cue" if media == "cd" else "dvd.iso")),
                   "-o", str(out), "-hs", str(hunk), "-c", base["codecs"], "-np", str(threads)]
            enc = run_measured(cmd)
            if enc["rc"] != 0 or not out.is_file():
                rows.append({"hunk": hunk, "failed": True, "error": enc["stderr"][-200:]})
                continue
            ver = run_measured([str(chdman), "verify", "-i", str(out)])
            rows.append({"hunk": hunk, "final_bytes": out.stat().st_size,
                         "encode_seconds": round(enc["wall"], 4),
                         "verify_seconds": round(ver["wall"], 4),
                         "verify_ok": ver["rc"] == 0})
        valid = [r for r in rows if not r.get("failed") and r.get("verify_ok")]
        selected = base["hunk"]
        decision = "initial hunk kept"
        if valid:
            best = min(valid, key=lambda r: r["final_bytes"])
            initial = next((r for r in valid if r["hunk"] == base["hunk"]), None)
            if initial is None:
                selected = best["hunk"]
                decision = "changed because initial hunk failed"
            else:
                improvement = (initial["final_bytes"] - best["final_bytes"]) / max(1, initial["final_bytes"])
                # Adopt only an equal or smaller hunk with a clear >=2% size benefit:
                # larger hunks are rejected because they reduce random-access granularity.
                if best["hunk"] <= initial["hunk"] and best["hunk"] != initial["hunk"] and improvement >= 0.02:
                    selected = best["hunk"]
                    decision = f"changed: {improvement*100:.1f}% smaller with equal/smaller hunk"
                elif best["hunk"] > initial["hunk"] and improvement > 0:
                    decision = (f"initial hunk kept; larger hunk {best['hunk']} would save "
                                f"{improvement*100:.1f}% on synthetic fixture but is rejected to preserve "
                                "random-access granularity")
                else:
                    decision = (f"initial hunk kept; best={best['hunk']} improvement="
                                f"{improvement*100:.2f}% below 2% threshold")
        results.append({"profileId": pid, "media": media, "rows": rows,
                        "selectedHunk": selected, "decision": decision})
    return results


def main() -> int:
    p = argparse.ArgumentParser()
    p.add_argument("--app", default=str(REPO / "versions/DEV.staging/application/DiscForge-CHD.exe"))
    p.add_argument("--out", required=True)
    p.add_argument("--runs", type=int, default=3)
    p.add_argument("--quick", action="store_true")
    p.add_argument("--chdman", default=str(REPO / "fontes/tools/chdman-x64.exe"))
    p.add_argument("--wrapper", default=str(REPO / "fontes/tools/chd-v4.exe"))
    p.add_argument("--work-dir", default=None)
    p.add_argument("--keep", action="store_true")
    args = p.parse_args()

    chdman, wrapper, app = Path(args.chdman), Path(args.wrapper), Path(args.app)
    if not chdman.is_file() or not wrapper.is_file():
        print("missing chdman/wrapper", file=sys.stderr)
        return 2
    if sha256(chdman) != CHDMAN_SHA or sha256(wrapper) != WRAPPER_SHA:
        print("pinned binary hash mismatch", file=sys.stderr)
        return 2
    keep = args.keep
    work = Path(args.work_dir) if args.work_dir else Path(tempfile.mkdtemp(prefix="discforge-bench-"))
    if work.exists() and args.work_dir:
        shutil.rmtree(work)
    work.mkdir(parents=True, exist_ok=True)
    fixtures = work / "fixtures"
    fixtures.mkdir(exist_ok=True)
    try:
        make_cd_fixture(fixtures / "cd.bin")
        make_dvd_fixture(fixtures / "dvd.iso")
        profiles = get_profiles(app, work)
        plans = variant_plan(profiles)
        runs = 1 if args.quick else max(1, args.runs)
        threads = os.cpu_count() or 1
        variants = []
        for plan in plans:
            variants.append(measure_variant(plan, chdman, wrapper, fixtures, work, runs, threads))
        alternates = evaluate_alternate_hunks(plans, chdman, fixtures, work, threads)
        report = {
            "schemaVersion": 1,
            "phase": "P1.0",
            "generatedAt": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
            "environment": {
                "platform": sys.platform,
                "logical_cpus": threads,
                "threads_used": threads,
                "parallelism": 1,
                "priority": "BELOW_NORMAL_PRIORITY_CLASS",
                "runs_per_variant": runs,
                "chdman": str(chdman), "chdman_sha256": CHDMAN_SHA,
                "wrapper": str(wrapper), "wrapper_sha256": WRAPPER_SHA,
                "fixtures": {
                    "cd_bin": {"bytes": (fixtures / "cd.bin").stat().st_size},
                    "dvd_iso": {"bytes": (fixtures / "dvd.iso").stat().st_size},
                },
                "note": "Synthetic fixtures on local hardware; timings hardware-specific.",
            },
            "variants": variants,
            "alternateHunks": alternates,
            "allIntegrity": all(v["integrity"] for v in variants),
        }
        out = Path(args.out)
        out.parent.mkdir(parents=True, exist_ok=True)
        out.write_text(json.dumps(report, indent=2), encoding="utf-8")
        print(f"BENCH_OK variants={len(variants)} alternates={len(alternates)} runs={runs} out={out}")
        return 0 if report["allIntegrity"] else 1
    finally:
        if not keep and not args.work_dir:
            shutil.rmtree(work, ignore_errors=True)


if __name__ == "__main__":
    raise SystemExit(main())
