#!/usr/bin/env python3
"""Centralized permanent test runner for DiscForge CHD.

Supports category selection, per-test child isolation/timeouts, synthetic
fixtures, structured JSON reports, statuses PASS/FAIL/BLOCKED/NOT RUN/SKIP,
consistent exit codes (0 pass, 1 test failure, 2 config/setup error), safe
cleanup and production installation independence.
"""
from __future__ import annotations

import argparse
import json
import os
import shutil
import subprocess
import sys
import time
import traceback
from pathlib import Path

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[1]
if str(HERE) not in sys.path:
    sys.path.insert(0, str(HERE))

from suite import common  # noqa: E402

TEST_MODULES = [
    "suite.test_unit",
    "suite.test_prior_app",
    "suite.test_chdman",
    "suite.test_wrapper_p05",
    "suite.test_resilience",
    "suite.test_packaging",
    "suite.test_ui_smoke",
    "suite.test_p10",
    "suite.test_p101",
    "suite.test_p11",
    "suite.test_p12",
    "suite.test_p13",
    "suite.test_p15",
    "suite.test_p161",
    "suite.test_p162",
    "suite.test_p17",
    "suite.test_p18",
    "suite.test_p20",
]


def load_registry():
    # Each child process imports the suite once; no reload to avoid duplicate registrations.
    common.TESTS.clear()
    import importlib
    for name in TEST_MODULES:
        importlib.import_module(name)
    return {t.id: t for t in common.TESTS}, common.TESTS


def kill_tree(pid: int):
    try:
        subprocess.run(["taskkill.exe", "/PID", str(pid), "/T", "/F"],
                       capture_output=True, timeout=20)
    except Exception:
        try:
            os.kill(pid, 9)
        except Exception:
            pass


def internal_run(test_id: str, context_path: str, result_path: str) -> int:
    registry, _ = load_registry()
    tdef = registry.get(test_id)
    result = {"id": test_id, "category": tdef.category if tdef else "unknown",
              "description": tdef.description if tdef else "",
              "status": "FAIL", "duration_seconds": 0.0, "detail": "", "error": ""}
    start = time.perf_counter()
    if tdef is None:
        result["error"] = "unknown test id"
    else:
        try:
            ctx = common.Context(json.loads(Path(context_path).read_text(encoding="utf-8")))
            detail = tdef.func(ctx)
            result["status"] = "PASS"
            result["detail"] = str(detail or "")
        except common.TestBlocked as exc:
            result["status"] = "BLOCKED"
            result["detail"] = str(exc)
        except Exception as exc:
            result["status"] = "FAIL"
            result["error"] = f"{type(exc).__name__}: {exc}"
            result["detail"] = traceback.format_exc()[-3000:]
    result["duration_seconds"] = round(time.perf_counter() - start, 3)
    Path(result_path).parent.mkdir(parents=True, exist_ok=True)
    Path(result_path).write_text(json.dumps(result, ensure_ascii=False, indent=2), encoding="utf-8")
    return 0 if result["status"] in ("PASS", "BLOCKED", "SKIP") else 1


def build_report(test_defs, rows, exit_code: int, selected_categories, excluded_categories):
    counts = {}
    category_counts = {}
    for row in rows:
        counts[row["status"]] = counts.get(row["status"], 0) + 1
        cat = row["category"]
        category_counts.setdefault(cat, {})
        category_counts[cat][row["status"]] = category_counts[cat].get(row["status"], 0) + 1
    return {
        "suite": "DiscForge CHD P1.0 permanent suite",
        "generated_at": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
        "exit_code": exit_code,
        "environment": {
            "os": sys.platform, "python": sys.version.split()[0], "logical_cpus": os.cpu_count(),
            "selected_categories": selected_categories, "excluded_categories": excluded_categories,
        },
        "counts": counts,
        "category_counts": category_counts,
        "total_tests": len(test_defs),
        "selected_tests": sum(1 for r in rows if r["status"] != "NOT RUN"),
        "results": rows,
    }


def main() -> int:
    p = argparse.ArgumentParser()
    p.add_argument("--app", default=str(REPO / "versions/DEV.staging/application/DiscForge-CHD.exe"))
    p.add_argument("--repo-root", default=str(REPO))
    p.add_argument("--work-dir", default=None)
    p.add_argument("--fixture-cache", default=None)
    p.add_argument("--categories", default=",".join(common.CATEGORIES))
    p.add_argument("--exclude", default="")
    p.add_argument("--report", default=None)
    p.add_argument("--list", action="store_true")
    p.add_argument("--keep", action="store_true")
    p.add_argument("--default-timeout", type=int, default=0)
    p.add_argument("--internal-run", default=None)
    p.add_argument("--context", default=None)
    p.add_argument("--result", default=None)
    args = p.parse_args()

    if args.internal_run:
        return internal_run(args.internal_run, args.context, args.result)

    registry, test_defs = load_registry()
    if args.list:
        for t in test_defs:
            print(f"{t.category:16} {t.id:52} {t.timeout:4}s  {t.description}")
        counts = {}
        for t in test_defs:
            counts[t.category] = counts.get(t.category, 0) + 1
        print("TOTAL", len(test_defs), counts)
        return 0

    selected = [c.strip() for c in args.categories.split(",") if c.strip()]
    excluded = [c.strip() for c in args.exclude.split(",") if c.strip()]
    unknown = [c for c in selected + excluded if c not in common.CATEGORIES]
    if unknown:
        print(f"Unknown categories: {unknown}; valid={common.CATEGORIES}", file=sys.stderr)
        return 2
    if not selected:
        print("No categories selected.", file=sys.stderr)
        return 2
    app = Path(args.app)
    if not app.is_absolute():
        app = (Path(args.repo_root) / app).resolve()
    if not app.is_file():
        print(f"Missing staged application: {app}", file=sys.stderr)
        return 2
    work = Path(args.work_dir) if args.work_dir else Path(os.environ.get("TEMP", tempfile_dir())) / ("discforge-suite-work-" + str(os.getpid()))
    official_cache = Path(args.fixture_cache) if args.fixture_cache else None
    try:
        ctx = common.prepare_work_context(Path(args.repo_root).resolve(), app, work, official_cache)
        context_file = work / "context.json"
        context_file.write_text(json.dumps(ctx.data, indent=2), encoding="utf-8")
    except Exception as exc:
        print(f"Setup error: {type(exc).__name__}: {exc}", file=sys.stderr)
        return 2

    rows = []
    any_fail = False
    try:
        for t in test_defs:
            if t.category not in selected or t.category in excluded:
                rows.append({"id": t.id, "category": t.category, "description": t.description,
                             "status": "NOT RUN", "duration_seconds": 0.0,
                             "detail": "category not selected or excluded", "error": ""})
                continue
            result_file = work / "results" / "_raw" / (t.id.replace("/", "_") + ".json")
            if result_file.exists():
                result_file.unlink()
            child_cmd = [sys.executable, "-B", str(Path(__file__).resolve()), "--internal-run", t.id,
                         "--context", str(context_file), "--result", str(result_file)]
            timeout = args.default_timeout if args.default_timeout > 0 else t.timeout
            start = time.perf_counter()
            proc = subprocess.Popen(child_cmd, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                                    text=True, encoding="utf-8", errors="replace")
            try:
                out, _ = proc.communicate(timeout=timeout)
                timed_out = False
            except subprocess.TimeoutExpired:
                kill_tree(proc.pid)
                try:
                    out, _ = proc.communicate(timeout=10)
                except Exception:
                    out = ""
                timed_out = True
            elapsed = time.perf_counter() - start
            if timed_out:
                row = {"id": t.id, "category": t.category, "description": t.description,
                       "status": "FAIL", "duration_seconds": round(elapsed, 3),
                       "detail": f"TIMEOUT after {timeout}s", "error": "timeout"}
            elif result_file.is_file():
                row = json.loads(result_file.read_text(encoding="utf-8"))
            else:
                row = {"id": t.id, "category": t.category, "description": t.description,
                       "status": "FAIL", "duration_seconds": round(elapsed, 3),
                       "detail": (out or "")[-2000:], "error": f"child exit {proc.returncode} without result"}
            rows.append(row)
            if row["status"] == "FAIL":
                any_fail = True
            message = (row.get("error") or row.get("detail") or "").replace("\r", " ").replace("\n", " | ")
            print(f"{row['status']:8} {t.category:16} {t.id:52} {row['duration_seconds']:7.2f}s  "
                  f"{message[:400]}")
    finally:
        pass

    exit_code = 1 if any_fail else 0
    report = build_report(test_defs, rows, exit_code, selected, excluded)
    if args.report:
        rp = Path(args.report)
        rp.parent.mkdir(parents=True, exist_ok=True)
        rp.write_text(json.dumps(report, indent=2, ensure_ascii=False), encoding="utf-8")
        print("Report:", rp)
    print("\n=== CATEGORY SUMMARY ===")
    for cat in common.CATEGORIES:
        cc = report["category_counts"].get(cat, {})
        if cc:
            print(f"{cat:16} " + " ".join(f"{k}={v}" for k, v in sorted(cc.items())))
    print("COUNTS", report["counts"], "EXIT", exit_code)
    if not args.keep and not args.work_dir:
        try:
            shutil.rmtree(work, ignore_errors=True)
        except Exception:
            pass
    else:
        print("Work dir:", work)
    return exit_code


def tempfile_dir() -> str:
    return os.environ.get("TEMP", r"C:\Windows\Temp")


if __name__ == "__main__":
    raise SystemExit(main())
