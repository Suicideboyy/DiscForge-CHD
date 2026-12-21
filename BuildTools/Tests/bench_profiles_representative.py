#!/usr/bin/env python3
"""Representative P1.0.1 benchmarks (64-512 MB mixed synthetic fixtures).

Uses the centralized app profile catalog and pinned integrated chdman/wrapper
binaries. Fixtures combine structured data, high/low entropy, repeated blocks,
PCM-like audio, a multi-track CD BIN/CUE and a DVD ISO. Sequential execution,
BELOW_NORMAL_PRIORITY_CLASS, >=3 repetitions per configuration by default.
"""
from __future__ import annotations

import argparse
import json
import os
import shutil
import statistics
import subprocess
import sys
import tempfile
import time
from pathlib import Path

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[1]
if str(HERE) not in sys.path:
    sys.path.insert(0, str(HERE))

import p101_common as common  # noqa: E402
import p101_fixtures as fixtures  # noqa: E402
from bench_profiles import (  # noqa: E402
    CHDMAN_SHA, WRAPPER_SHA, _info_number, get_profiles, run_measured, variant_plan
)


def measure_variant(plan: dict, chdman: Path, wrapper: Path, cd: dict, dvd: dict,
                    work: Path, runs: int, threads: int) -> dict:
    media = plan["media"]
    if media == "cd":
        input_arg = Path(cd["cue"])
        original = Path(cd["path"])
    else:
        input_arg = Path(dvd["path"])
        original = input_arg
    original_bytes = original.stat().st_size
    samples = []
    for index in range(runs):
        out_dir = work / "runs" / f"{plan['profileId']}-{media}-{index}"
        if out_dir.exists():
            shutil.rmtree(out_dir)
        out_dir.mkdir(parents=True)
        v5 = out_dir / "encoded.chd"
        enc = run_measured([str(chdman), plan["command"], "-i", str(input_arg), "-o", str(v5),
                            "-hs", str(plan["hunk"]), "-c", plan["codecs"], "-np", str(threads)])
        if enc["rc"] != 0 or not v5.is_file():
            raise RuntimeError(f"encode failed {plan['profileId']}/{media}: {enc['stderr'][-500:]}")
        wrapper_metrics = None
        final = v5
        if plan["usesWrapper"]:
            wrapped = out_dir / "wrapped-v4.chd"
            w = run_measured([str(wrapper), str(v5), str(wrapped)])
            if w["rc"] != 0 or not wrapped.is_file():
                raise RuntimeError(f"wrapper failed {plan['profileId']}/{media}: {w['stderr'][-500:]}")
            wrapper_metrics = w
            final = wrapped
        final_bytes = final.stat().st_size
        verify = run_measured([str(chdman), "verify", "-i", str(final)])
        if verify["rc"] != 0:
            raise RuntimeError(f"verify failed {plan['profileId']}/{media}: {verify['stderr'][-400:]}")
        if media == "cd":
            ex_cue, ex_bin = out_dir / "verify.cue", out_dir / "verify.bin"
            ext = run_measured([str(chdman), "extractcd", "-i", str(final), "-o", str(ex_cue),
                                "-ob", str(ex_bin)])
            if ext["rc"] != 0 or not ex_bin.is_file() or fixtures.sha256(ex_bin) != fixtures.sha256(original):
                raise RuntimeError(f"CD extract/hash mismatch {plan['profileId']}/{media}")
        else:
            ex_iso = out_dir / "verify.iso"
            ext = run_measured([str(chdman), "extractdvd", "-i", str(final), "-o", str(ex_iso)])
            if ext["rc"] != 0 or not ex_iso.is_file() or fixtures.sha256(ex_iso) != fixtures.sha256(original):
                raise RuntimeError(f"DVD extract/hash mismatch {plan['profileId']}/{media}")
        info = run_measured([str(chdman), "info", "-i", str(final)])
        version = int.from_bytes(final.read_bytes()[12:16], "big")
        if version != plan["chdVersion"]:
            raise RuntimeError(f"version mismatch {plan['profileId']} {version} != {plan['chdVersion']}")
        if info["rc"] != 0:
            raise RuntimeError(f"info failed {plan['profileId']}/{media}: {info['stderr'][-300:]}")
        hunk_reported = _info_number(info["stdout"], "Hunk Size")
        if hunk_reported != plan["hunk"]:
            raise RuntimeError(f"hunk mismatch {plan['profileId']}/{media} {hunk_reported} != {plan['hunk']}")
        total_seconds = max(0.000001, enc["wall"] + (wrapper_metrics["wall"] if wrapper_metrics else 0.0))
        throughput = (original_bytes / 1048576.0) / total_seconds
        sample = {
            "encode_seconds": round(enc["wall"], 4),
            "wrapper_seconds": round(wrapper_metrics["wall"], 4) if wrapper_metrics else 0.0,
            "verify_seconds": round(verify["wall"], 4),
            "extract_seconds": round(ext["wall"], 4),
            "final_bytes": final_bytes,
            "original_bytes": original_bytes,
            "compression_ratio": round(final_bytes / original_bytes, 5),
            "size_reduction_percent": round((1.0 - final_bytes / original_bytes) * 100.0, 2),
            "encode_mb_per_second": round((original_bytes / 1048576.0) / max(0.000001, enc["wall"]), 2),
            "throughput_mb_per_second": round(throughput, 2),
            "cpu_user_seconds": round(enc["cpu_user"] + (wrapper_metrics["cpu_user"] if wrapper_metrics else 0.0), 4),
            "cpu_kernel_seconds": round(enc["cpu_kernel"] + (wrapper_metrics["cpu_kernel"] if wrapper_metrics else 0.0), 4),
            "cpu_total_seconds": round(enc["cpu_total"] + (wrapper_metrics["cpu_total"] if wrapper_metrics else 0.0), 4),
            "peak_working_set_mb": round(max(enc["peak_mb"], wrapper_metrics["peak_mb"] if wrapper_metrics else 0.0), 2),
            "chd_version": version,
            "hunk_reported": hunk_reported,
            "sha256": fixtures.sha256(final),
            "integrity": True,
        }
        samples.append(sample)
    median = {}
    for key in ("encode_seconds", "wrapper_seconds", "verify_seconds", "extract_seconds",
                "final_bytes", "original_bytes", "compression_ratio", "size_reduction_percent",
                "encode_mb_per_second", "throughput_mb_per_second", "cpu_user_seconds",
                "cpu_kernel_seconds", "cpu_total_seconds", "peak_working_set_mb"):
        median[key] = round(statistics.median([s[key] for s in samples]), 4)
    return {
        **plan,
        "threads": threads,
        "runs": runs,
        "median": median,
        "samples": samples,
        "integrity": all(s["integrity"] for s in samples),
    }


def compare(values: list[dict]) -> list[dict]:
    lookup = {(v["profileId"], v["media"]): v["median"] for v in values}
    pairs = [
        ("ps1-performance", "ps1-smallest", "cd"),
        ("ps2-performance", "ps2-smallest", "cd"),
        ("ps2-performance", "ps2-smallest", "dvd"),
    ]
    result = []
    for perf_id, small_id, media in pairs:
        perf = lookup.get((perf_id, media))
        small = lookup.get((small_id, media))
        if not perf or not small:
            continue
        size_delta = (small["final_bytes"] - perf["final_bytes"]) / max(1, perf["final_bytes"]) * 100.0
        speed_ratio = perf["throughput_mb_per_second"] / max(0.001, small["throughput_mb_per_second"])
        result.append({
            "media": media, "performanceProfile": perf_id, "smallestProfile": small_id,
            "performanceBytes": perf["final_bytes"], "smallestBytes": small["final_bytes"],
            "smallestSizeDeltaPercent": round(size_delta, 2),
            "performanceThroughputMBps": perf["throughput_mb_per_second"],
            "smallestThroughputMBps": small["throughput_mb_per_second"],
            "performanceSpeedRatioVsSmallest": round(speed_ratio, 2),
            "note": "Content-dependent: smallest-size profile tries multiple codecs per block; "
                    "it is usually smaller/equal but not guaranteed smaller for every input and may be slower.",
        })
    for media_pair in (("ps2-performance", "cd", "dvd"), ("ps2-smallest", "cd", "dvd")):
        pid, m1, m2 = media_pair
        a = lookup.get((pid, m1))
        b = lookup.get((pid, m2))
        if a and b:
            result.append({
                "profileId": pid, "comparison": f"{m1.upper()} vs {m2.upper()}",
                "cdThroughputMBps": a["throughput_mb_per_second"],
                "dvdThroughputMBps": b["throughput_mb_per_second"],
                "cdFinalBytes": a["final_bytes"], "dvdFinalBytes": b["final_bytes"],
                "note": "Different fixture sizes/content; compare throughput within the same media family.",
            })
    return result


def main() -> int:
    p = argparse.ArgumentParser()
    p.add_argument("--app", default=str(REPO / "versions/DEV.staging/application/DiscForge-CHD.exe"))
    p.add_argument("--out", required=True)
    p.add_argument("--runs", type=int, default=3)
    p.add_argument("--size-mb", type=int, default=64)
    p.add_argument("--work-dir", default=None)
    p.add_argument("--keep", action="store_true")
    p.add_argument("--chdman", default=str(REPO / "fontes/tools/chdman-x64.exe"))
    p.add_argument("--wrapper", default=str(REPO / "fontes/tools/chd-v4.exe"))
    args = p.parse_args()
    if args.size_mb < 64 or args.size_mb > 512:
        print("fixture size must be between 64 and 512 MB", file=sys.stderr)
        return 2
    chdman, wrapper, app = Path(args.chdman), Path(args.wrapper), Path(args.app)
    if fixtures.sha256(chdman) != CHDMAN_SHA or fixtures.sha256(wrapper) != WRAPPER_SHA:
        print("pinned binary hash mismatch", file=sys.stderr)
        return 2
    work = Path(args.work_dir) if args.work_dir else Path(tempfile.mkdtemp(prefix="discforge-p101-bench-"))
    if args.work_dir and work.exists():
        shutil.rmtree(work)
    work.mkdir(parents=True, exist_ok=True)
    try:
        print("generating representative fixtures...", flush=True)
        cd = fixtures.write_multitrack_cd(work / "fixtures" / "cd", args.size_mb)
        dvd = fixtures.write_dvd_iso(work / "fixtures" / "dvd" / "dvd.iso", args.size_mb)
        profiles = get_profiles(app, work)
        plans = variant_plan(profiles)
        runs = max(1, args.runs)
        threads = os.cpu_count() or 1
        variants = []
        for plan in plans:
            print(f"running {plan['profileId']}/{plan['media']} x{runs}...", flush=True)
            variants.append(measure_variant(plan, chdman, wrapper, cd, dvd, work, runs, threads))
        report = {
            "schemaVersion": 1,
            "phase": "P1.0.1-representative",
            "generatedAt": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
            "environment": {
                "platform": sys.platform, "logical_cpus": threads, "threads_used": threads,
                "parallelism": 1, "priority": "BELOW_NORMAL_PRIORITY_CLASS",
                "runs_per_variant": runs, "fixture_size_mb": args.size_mb,
                "fixture_size_range_mb": "64-512",
                "source_fingerprint": common.source_fingerprint(),
                "app_sha256": common.sha256_file(app),
                "generator_sha256": common.sha256_file(HERE / "p101_fixtures.py"),
                "benchmark_script_sha256": common.sha256_file(Path(__file__)),
                "chdman": str(chdman), "chdman_sha256": CHDMAN_SHA,
                "wrapper": str(wrapper), "wrapper_sha256": WRAPPER_SHA,
                "fixtures": {"cd_multitrack": cd, "dvd_iso": dvd},
                "note": "Synthetic representative fixtures on local hardware; timings are host-specific.",
            },
            "variants": variants,
            "comparisons": compare(variants),
            "allIntegrity": all(v["integrity"] for v in variants),
            "profileCaveat": "Size results depend on input content; smallest-size profiles select the "
                             "smallest block result among configured codecs and are not guaranteed to "
                             "be smaller for every input. Codecs/parameters were not changed without evidence.",
        }
        out = Path(args.out)
        out.parent.mkdir(parents=True, exist_ok=True)
        out.write_text(json.dumps(report, indent=2), encoding="utf-8")
        print(f"REP_BENCH_OK variants={len(variants)} runs={runs} size_mb={args.size_mb} "
              f"integrity={report['allIntegrity']} out={out}", flush=True)
        return 0 if report["allIntegrity"] else 1
    finally:
        if not args.keep and not args.work_dir:
            shutil.rmtree(work, ignore_errors=True)


if __name__ == "__main__":
    raise SystemExit(main())
