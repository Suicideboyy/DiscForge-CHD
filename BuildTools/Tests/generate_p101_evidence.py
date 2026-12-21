#!/usr/bin/env python3
"""Generate P1.0.1 local DEV evidence (ignored under versions/DEV/p101).

Runs UI smoke, real conversion UI test and representative benchmarks on the
built staging app, then writes hashed evidence-manifest.json tying every
artifact and its source fingerprint to the candidate build.
"""
from __future__ import annotations

import argparse
import json
import os
import shutil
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
from suite.isolated_desktop import run_on_isolated_desktop  # noqa: E402


def file_entry(path: Path) -> dict:
    return {"size": path.stat().st_size, "sha256": common.sha256_file(path)}


def collect_files(root: Path, patterns: list[str]) -> dict:
    result = {}
    for pattern in patterns:
        for p in sorted(root.glob(pattern)):
            if p.is_file():
                result[p.relative_to(root).as_posix()] = file_entry(p)
    return result


def main() -> int:
    p = argparse.ArgumentParser()
    p.add_argument("--app", default=str(REPO / "versions/DEV.staging/application/DiscForge-CHD.exe"))
    p.add_argument("--out", default=str(REPO / "versions/DEV/p101"))
    p.add_argument("--size-mb", type=int, default=64)
    p.add_argument("--phase", default="P1.0.1")
    p.add_argument("--runs", type=int, default=3)
    p.add_argument("--skip-smoke", action="store_true")
    p.add_argument("--skip-real", action="store_true")
    p.add_argument("--skip-benchmark", action="store_true")
    args = p.parse_args()
    if not (64 <= args.size_mb <= 512) or args.runs < 1:
        print("invalid size/runs", file=sys.stderr)
        return 2
    app = Path(args.app).resolve()
    out = Path(args.out).resolve()
    out.mkdir(parents=True, exist_ok=True)
    if not app.is_file():
        print("missing app " + str(app), file=sys.stderr)
        return 2
    python = sys.executable

    after = out / "after"
    real = out / "real-conversion"
    bench_out = out / "profile-benchmarks-representative.json"
    if not args.skip_smoke:
        if after.exists():
            shutil.rmtree(after)
        after.mkdir(parents=True)
        smoke_data = Path(tempfile.mkdtemp(prefix="p101-smoke-data-"))
        try:
            rc = run_on_isolated_desktop(app, ["--ui-smoke", str(after / "report.txt")],
                                         cwd=app.parent,
                                         env={**os.environ, "CHDOPT_DATA_ROOT": str(smoke_data)},
                                         timeout=240)
            report_text = (after / "report.txt").read_text(encoding="utf-8", errors="replace") \
                if (after / "report.txt").is_file() else ""
            if rc != 0 or not report_text or report_text.startswith("FAILURE:"):
                print(f"smoke failed rc={rc}: {report_text[:600]}", file=sys.stderr)
                return 1
        finally:
            shutil.rmtree(smoke_data, ignore_errors=True)
            shutil.rmtree(after / "ui-smoke-fixture", ignore_errors=True)
    if not args.skip_real:
        if real.exists():
            shutil.rmtree(real)
        cp = subprocess.run([python, "-B", str(HERE / "run_real_conversion_ui.py"),
                             "--app", str(app), "--out", str(real), "--size-mb", str(args.size_mb)],
                            capture_output=True, text=True, encoding="utf-8", errors="replace",
                            timeout=360)
        print((cp.stdout or "").strip(), flush=True)
        if cp.returncode != 0:
            print((cp.stderr or "")[-800:], file=sys.stderr)
            return 1
        shutil.rmtree(real / "cache", ignore_errors=True)
    if not args.skip_benchmark:
        cp = subprocess.run([python, "-B", str(HERE / "bench_profiles_representative.py"),
                             "--app", str(app), "--out", str(bench_out),
                             "--runs", str(args.runs), "--size-mb", str(args.size_mb)],
                            capture_output=True, text=True, encoding="utf-8", errors="replace",
                            timeout=1200)
        print((cp.stdout or "").strip(), flush=True)
        if cp.returncode != 0:
            print((cp.stderr or "")[-800:], file=sys.stderr)
            return 1

    before = out / "before"
    before_files = collect_files(before, ["*.png"]) if before.is_dir() else {}
    after_files = collect_files(after, ["report.txt", "report.txt*.png", "report.txt.log-export.txt"]) \
        if after.is_dir() else {}
    real_files = {}
    if real.is_dir():
        for pth in sorted(real.iterdir()):
            if pth.is_file() and (pth.name == "report.json" or pth.name.startswith("conversion")):
                real_files[pth.name] = file_entry(pth)
    manifest = {
        "phase": args.phase,
        "generatedAt": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
        "app": str(app),
        "appSha256": common.sha256_file(app),
        "appDll": str(app.parent / "app/DiscForge-CHD.dll"),
        "appDllSha256": common.sha256_file(app.parent / "app/DiscForge-CHD.dll"),
        "sourceFingerprint": common.source_fingerprint(REPO),
        "fixtureSizeMb": args.size_mb,
        "runsPerVariant": args.runs,
        "before": {"count": len(before_files), "files": before_files},
        "after": {"count": len(after_files), "files": after_files},
        "realConversion": {"count": len(real_files), "files": real_files},
        "benchmark": {"files": {"profile-benchmarks-representative.json": file_entry(bench_out)}} \
            if bench_out.is_file() else {"files": {}},
    }
    manifest_path = out / "evidence-manifest.json"
    manifest_path.write_text(json.dumps(manifest, indent=2), encoding="utf-8")
    print(f"EVIDENCE_OK after={len(after_files)} real={len(real_files)} before={len(before_files)} "
          f"benchmark={bench_out.is_file()} manifest={manifest_path}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
