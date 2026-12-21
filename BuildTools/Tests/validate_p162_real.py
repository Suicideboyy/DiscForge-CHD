#!/usr/bin/env python3
"""Read-only P1.6.2 real-folder validation (no benchmarks, no production mutation).

Stage 1 analyzes the isolated real folder once; stage 2 reopens the same isolated
data root proving 0 content reads and no index rewrite; stage 3 selects at least
five real games consecutively with live providers respecting their rate limits.
The owner's collection is snapshotted by metadata only before/after.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import os
import shutil
import sys
import tempfile
import time
from pathlib import Path

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[1]
sys.path.insert(0, str(HERE))
import p162_fixtures  # noqa: E402
from suite.isolated_desktop import run_on_isolated_desktop  # noqa: E402


def sha256(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def snapshot_metadata(root: Path) -> dict:
    result = {}
    for current, dirs, files in os.walk(root):
        base = Path(current)
        for name in sorted(dirs):
            p = base / name
            st = p.stat()
            result[p.relative_to(root).as_posix() + "/"] = ["dir", st.st_mtime_ns]
        for name in sorted(files):
            p = base / name
            st = p.stat()
            result[p.relative_to(root).as_posix()] = [st.st_size, st.st_mtime_ns]
    return result


def write_json(path: Path, data) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(data, indent=2, ensure_ascii=False), encoding="utf-8")


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--app", default=str(REPO / "versions/DEV.staging/application/DiscForge-CHD.exe"))
    parser.add_argument("--folder", default=os.environ.get("CHDOPT_REAL_FOLDER", ""))
    parser.add_argument("--out", default=str(REPO / "versions/DEV/p162/real-validation.json"))
    parser.add_argument("--keep-work", action="store_true")
    args = parser.parse_args()
    app = Path(args.app).resolve()
    folder = Path(args.folder).resolve()
    out_path = Path(args.out).resolve()
    if not app.is_file() or not folder.is_dir():
        print(f"missing app or folder: app={app.is_file()} folder={folder.is_dir()}", file=sys.stderr)
        return 2
    out_dir = out_path.parent
    shots = out_dir / "real-ui-shots"
    if shots.exists():
        shutil.rmtree(shots)
    shots.mkdir(parents=True, exist_ok=True)
    work = Path(tempfile.mkdtemp(prefix="discforge-p162-real-"))
    data = work / "data"
    cache = work / "cache"
    cache.mkdir(parents=True, exist_ok=True)
    report = {
        "phase": "P1.6.2",
        "generatedAt": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
        "folder": str(folder),
        "app": str(app),
        "passed": False,
    }
    before = snapshot_metadata(folder)
    try:
        # Online disabled for the first analysis and unchanged reopen stages.
        pref = p162_fixtures.write_preferences(
            data, str(folder), str(folder / "otimizados"), online=False,
            auto_identify=False, load_covers=False)
        env = os.environ.copy()
        env["CHDOPT_DATA_ROOT"] = str(data)
        env["CHDOPT_TEST_CACHE"] = str(cache)

        def run_stage(name: str, args_prefix: list[str], timeout: int,
                      report_first: bool = False) -> tuple[int, dict]:
            rep = work / f"{name}.json"
            if rep.exists():
                rep.unlink()
            args = (args_prefix + [str(rep)]) if report_first else (args_prefix + [str(rep)])
            # Special CLI modes: --p162-real-test <report> <folder> <shots>.
            if args_prefix and args_prefix[0] == "--p162-real-test":
                args = args_prefix
            started = time.time()
            rc = run_on_isolated_desktop(app, args, cwd=app.parent,
                                         env=env, timeout=timeout)
            elapsed = round(time.time() - started, 3)
            payload = json.loads(rep.read_text(encoding="utf-8")) if rep.is_file() else {}
            payload["_rc"] = rc
            payload["_elapsedSeconds"] = elapsed
            return rc, payload

        rc1, first = run_stage("first", ["--p162-startup-test"], 900)
        index_path = data / "DiscForge CHD" / "analysis-index.json"
        index_sig1 = {
            "size": index_path.stat().st_size,
            "sha256": sha256(index_path),
            "mtime_ns": index_path.stat().st_mtime_ns,
        } if index_path.is_file() else {}
        rc2, reopen = run_stage("reopen", ["--p162-startup-test"], 300)
        index_sig2 = {
            "size": index_path.stat().st_size,
            "sha256": sha256(index_path),
            "mtime_ns": index_path.stat().st_mtime_ns,
        } if index_path.is_file() else {}

        # Stage 3: enable live online lookup + covers and select five real games.
        p162_fixtures.write_preferences(
            data, str(folder), str(folder / "otimizados"), online=True,
            auto_identify=True, load_covers=True)
        real_report = work / "real.json"
        rc3, real = run_stage("real", ["--p162-real-test", str(real_report),
                                      str(folder), str(shots)], 360)

        after = snapshot_metadata(folder)
        logs1 = "\n".join(first.get("logLines", []))
        logs2 = "\n".join(reopen.get("logLines", []))
        d1 = first.get("diagnostics", {})
        d2 = reopen.get("diagnostics", {})
        first_ok = (
            rc1 == 0 and first.get("passed") is True
            and first.get("queueCount", 0) > 100
            and first.get("indexCount") == first.get("queueCount")
            and d1.get("contentReads", 0) > 0
            and "Queue restored:" in logs1 and "Analysis completed." in logs1
            and index_sig1.get("size", 0) > 0
        )
        reopen_ok = (
            rc2 == 0 and reopen.get("passed") is True
            and reopen.get("queueCount") == first.get("queueCount")
            and reopen.get("indexCount") == first.get("queueCount")
            and d2.get("contentReads") == 0 and d2.get("archiveOpens") == 0
            and d2.get("discHeaderReads") == 0 and d2.get("chdInfoRuns") == 0
            and d2.get("indexReused") == reopen.get("queueCount")
            and "Analyses reused from index:" in logs2
            and "New files: 0." in logs2 and "Modified files: 0." in logs2
            and "Analysis completed." in logs2 and "Application idle." in logs2
            and reopen.get("readyStatus") is True
            and index_sig1 == index_sig2
            and reopen.get("idleReadBytes", 0) <= 65536
            and reopen.get("idleWriteBytes", 0) <= 65536
        )
        real_ok = rc3 == 0 and real.get("passed") is True
        report.update({
            "firstAnalysis": first,
            "reopen": reopen,
            "reopenIndexSignature": {"first": index_sig1, "reopen": index_sig2,
                                     "unchanged": index_sig1 == index_sig2},
            "realSelection": real,
            "screenshots": sorted(p.name for p in shots.glob("*.png")),
            "folderSnapshot": {"entries": len(before), "unchangedMetadataOnly": before == after},
            "checks": {"firstAnalysis": first_ok, "unchangedReopen": reopen_ok,
                       "liveFiveSelections": real_ok,
                       "folderReadOnly": before == after},
            "passed": bool(first_ok and reopen_ok and real_ok and before == after),
        })
        write_json(out_path, report)
        print(json.dumps({
            "passed": report["passed"],
            "queue": first.get("queueCount"),
            "firstContentReads": d1.get("contentReads"),
            "firstIdleRead": first.get("idleReadBytes"),
            "firstIdleWrite": first.get("idleWriteBytes"),
            "reopenContentReads": d2.get("contentReads"),
            "reopenReused": d2.get("indexReused"),
            "reopenIndexUnchanged": index_sig1 == index_sig2,
            "reopenIdleRead": reopen.get("idleReadBytes"),
            "reopenIdleWrite": reopen.get("idleWriteBytes"),
            "realPassed": real.get("passed"),
            "realSelected": real.get("selectedCount"),
            "realIdentified": real.get("allIdentified"),
            "realIdleRead": real.get("idleReadBytes"),
            "realIdleWrite": real.get("idleWriteBytes"),
            "folderReadOnly": before == after,
            "out": str(out_path),
        }, indent=2))
        return 0 if report["passed"] else 1
    finally:
        if not args.keep_work:
            shutil.rmtree(work, ignore_errors=True)


if __name__ == "__main__":
    raise SystemExit(main())
