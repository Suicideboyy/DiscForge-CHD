#!/usr/bin/env python3
"""Live isolated-desktop evidence: metadata + cover visible while archive extraction
is still running. Separate from the automated suite (no live dependency)."""
from __future__ import annotations

import argparse
import json
import os
import sys
import tempfile
import zipfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[1]
if str(HERE) not in sys.path:
    sys.path.insert(0, str(HERE))
from suite import common  # noqa: E402
from suite.isolated_desktop import run_on_isolated_desktop  # noqa: E402


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--app", default=str(REPO / "versions/DEV.staging/application/DiscForge-CHD.exe"))
    ap.add_argument("--out", default=str(REPO / "versions/DEV/p13-p14"))
    args = ap.parse_args()
    app = Path(args.app).resolve()
    out = Path(args.out).resolve(); out.mkdir(parents=True, exist_ok=True)
    work = Path(tempfile.mkdtemp(prefix="p13-live-meta-"))
    inp = work / "input"; outdir = work / "output"; inp.mkdir(); outdir.mkdir()
    iso = common.build_iso_bytes("PS2", "SLUS-20001") + b"\x00" * (16 * 1024 * 1024 - 65536)
    with zipfile.ZipFile(inp / "SLUS-20001.zip", "w", compression=zipfile.ZIP_DEFLATED) as z:
        z.writestr("SLUS-20001.iso", iso)
    report = out / "metadata-during-extraction.json"
    shot = out / "metadata-during-extraction.png"
    env = os.environ.copy()
    env["CHDOPT_DATA_ROOT"] = str(work / "data")
    env["CHDOPT_TEST_CACHE"] = str(work / "cache")
    env["CHDOPT_TEST_EXTRACT_DELAY_MS"] = "25"
    rc = run_on_isolated_desktop(app, ["--p13-ui-cancel-test", str(report), "metadata",
                                       str(inp), str(outdir), str(shot)],
                                 cwd=app.parent, env=env, timeout=120)
    print(f"LIVE_METADATA_UI rc={rc} report={report} shot={shot}")
    if report.is_file():
        data = json.loads(report.read_text(encoding="utf-8"))
        print(json.dumps(data, indent=2, ensure_ascii=False)[:2000])
        return 0 if data.get("passed") else 1
    return 1


if __name__ == "__main__":
    raise SystemExit(main())
