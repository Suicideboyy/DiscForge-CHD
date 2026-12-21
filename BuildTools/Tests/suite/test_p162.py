"""P1.6.2 tests: persistent incremental technical analysis index, idle reuse,
background cancellation/status/log transparency, unified automatic metadata/cover
lookup for every selected game, close-during-analysis cleanup, gate coverage."""
from __future__ import annotations

import json
import shutil
import sys
from pathlib import Path

from suite import common
from suite.isolated_desktop import run_on_isolated_desktop

REPO = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(REPO / "BuildTools/Tests"))
import p162_fixtures  # noqa: E402


def _self(ctx, case: str, timeout: int = 180) -> dict:
    work = ctx.test_dir("p162_" + case)
    out = work / f"{case}.json"
    cp = ctx.run_app(["--p162-test", case, str(out)], timeout=timeout)
    if not out.is_file():
        raise AssertionError(f"{case}: no report rc={cp.returncode} {(cp.stdout + cp.stderr)[-500:]}")
    data = json.loads(out.read_text(encoding="utf-8"))
    if cp.returncode != 0 or data.get("passed") is not True:
        raise AssertionError(f"{case}: rc={cp.returncode} {data.get('detail')}")
    return data


def _desktop(ctx, args: list[str], data_root: Path, extra_env: dict | None = None,
             timeout: int = 300) -> int:
    env = ctx.env({"CHDOPT_DATA_ROOT": str(data_root),
                   "CHDOPT_TEST_CACHE": str(data_root.parent / "cache")})
    if extra_env:
        env.update(extra_env)
    return run_on_isolated_desktop(ctx.app, args, cwd=ctx.app_root, env=env, timeout=timeout)


def _tree(root: Path) -> dict:
    result = {}
    if root.exists():
        for p in sorted(root.rglob("*")):
            if p.is_file():
                result[p.relative_to(root).as_posix()] = (p.stat().st_size, common.sha256(p))
    return result


@common.test("p162_index_lifecycle_self", "integration",
             "Persistent incremental index: reopen reuse with zero content reads/no rewrite, new/modified/removed, "
             "CUE/BIN and multipart volume dependencies, missing CUE cached invalid", 180)
def index_lifecycle(ctx):
    return _self(ctx, "index_lifecycle")["detail"]


@common.test("p162_index_recovery_bounds_self", "unit",
             "Index corruption/version recovery, atomic clean rewrite, entry and byte bounds", 120)
def index_recovery(ctx):
    return _self(ctx, "index_recovery_bounds")["detail"]


@common.test("p162_analysis_gate_cancel_self", "security",
             "Single-flight analysis I/O gate (max concurrent 1), canceled/pre-canceled analysis never persisted",
             120)
def gate_cancel(ctx):
    return _self(ctx, "analysis_gate_cancel")["detail"]


@common.test("p162_ui_auto_lookup_all_selections", "ui-smoke",
             "Isolated UI selects 6 games consecutively via real selection events: every selection automatically "
             "loads metadata+cover without Retry, no queue-proportional requests, analysis status/log/idle/index",
             300)
def ui_auto_lookup(ctx):
    work = ctx.test_dir("p162_ui_auto")
    fixtures = p162_fixtures.build_selection_fixtures(work / "fixtures")
    data_root = work / "data"
    p162_fixtures.write_preferences(data_root, "", "", online=True, auto_identify=True, load_covers=True)
    shots = work / "shots"
    report = work / "report.json"
    before = _tree(fixtures)
    rc = _desktop(ctx, ["--p162-ui-test", str(report), str(fixtures), str(shots)], data_root, timeout=260)
    if not report.is_file():
        raise AssertionError(f"p162 UI report missing rc={rc}")
    data = json.loads(report.read_text(encoding="utf-8"))
    if data.get("passed") is not True:
        raise AssertionError(f"p162 UI failed: {json.dumps(data, ensure_ascii=False)[:4000]}")
    flags = ("statusAnalyzingImmediately", "statusAnalyzingCleared", "allAutomatic",
             "selectionEventsFired", "idleOk", "noEncode", "logAnalysis", "logLookup",
             "idleLogged", "readyFinal", "indexFile")
    for key in flags:
        if data.get(key) is not True:
            raise AssertionError(f"p162 UI flag {key} not true: {data.get(key)}")
    items = data.get("perItem", [])
    if len(items) != 5 or any(not i.get("selected") or not i.get("identified") or not i.get("cover")
                              or not i.get("noManual") for i in items):
        raise AssertionError(f"per-item automatic lookup mismatch: {items}")
    if data.get("queueCount") != 6 or data.get("requestsTotal", 99) > 16:
        raise AssertionError(f"request boundedness mismatch: queue={data.get('queueCount')} "
                             f"requests={data.get('requestsTotal')}")
    if _tree(fixtures) != before or (fixtures / "temp").exists():
        raise AssertionError("selection identification modified/extracted fixtures")
    shots2 = sorted(shots.glob("*.png")) if shots.exists() else []
    if len(shots2) < 3 or any(p.stat().st_size < 5000 for p in shots2):
        raise AssertionError(f"missing/empty P162 screenshots: {[p.name for p in shots2]}")
    return (f"6 consecutive selections automatic metadata+cover (no Retry), requests={data['requestsTotal']}, "
            f"status analyzing->ready, analysis/idle logs, index={data.get('indexCount')} entries; "
            f"{len(shots2)} screenshots; timing={data.get('timingMs')}ms")


@common.test("p162_ui_startup_index_reuse_incremental", "ui-smoke",
             "Isolated startup reopen reuses unchanged fixtures with 0 content reads and 0 index rewrite; "
             "new/modified/removed fixture refresh analyzes only changed files and removes missing refs", 360)
def ui_startup_incremental(ctx):
    work = ctx.test_dir("p162_startup")
    fixtures = p162_fixtures.build_incremental_fixtures(work / "fixtures")
    output = work / "output"
    output.mkdir(parents=True, exist_ok=True)
    data_root = work / "data"
    p162_fixtures.write_preferences(data_root, str(fixtures), str(output))

    def run_stage(name: str) -> dict:
        report = work / f"{name}.json"
        rc = _desktop(ctx, ["--p162-startup-test", str(report)], data_root, timeout=150)
        if rc != 0 or not report.is_file():
            raise AssertionError(f"{name}: startup report missing rc={rc}")
        data = json.loads(report.read_text(encoding="utf-8"))
        if data.get("passed") is not True:
            raise AssertionError(f"{name}: startup failed: {data}")
        return data

    first = run_stage("first")
    logs1 = "\n".join(first.get("logLines", []))
    if first.get("queueCount") != 3 or first.get("indexCount") != 3:
        raise AssertionError(f"first analysis queue/index mismatch: {first.get('queueCount')}/"
                             f"{first.get('indexCount')}")
    diag1 = first.get("diagnostics", {})
    if diag1.get("contentReads", 0) <= 0 or "Queue restored: 3 files." not in logs1 \
            or "New files: 3." not in logs1 or "Analysis completed." not in logs1:
        raise AssertionError(f"first analysis diagnostics/log mismatch: {diag1} logs={logs1[:1500]}")
    index_path = data_root / "DiscForge CHD" / "analysis-index.json"
    if not index_path.is_file():
        raise AssertionError("analysis index file missing after first startup")
    index_before = (index_path.stat().st_size, index_path.stat().st_mtime_ns, common.sha256(index_path))

    second = run_stage("reopen")
    logs2 = "\n".join(second.get("logLines", []))
    diag2 = second.get("diagnostics", {})
    if second.get("queueCount") != 3 or second.get("indexCount") != 3:
        raise AssertionError(f"reopen queue/index mismatch: {second.get('queueCount')}/{second.get('indexCount')}")
    if diag2.get("contentReads") != 0 or diag2.get("archiveOpens") != 0 \
            or diag2.get("discHeaderReads") != 0 or diag2.get("indexReused") != 3:
        raise AssertionError(f"unchanged reopen read content: {diag2}")
    for marker in ("Analyses reused from index: 3.", "New files: 0.", "Modified files: 0.",
                   "No new or modified files; reused from index.", "Analysis completed.",
                   "Application idle."):
        if marker not in logs2:
            raise AssertionError(f"reopen log missing marker {marker!r}: {logs2[:2000]}")
    if not second.get("readyStatus") or second.get("running") or second.get("analysisPending") \
            or second.get("gameBusy"):
        raise AssertionError(f"reopen not idle/ready: status={second.get('status')}")
    index_after = (index_path.stat().st_size, index_path.stat().st_mtime_ns, common.sha256(index_path))
    if index_before != index_after:
        raise AssertionError("unchanged reopen rewrote the analysis index")

    mutation = p162_fixtures.mutate_incremental_fixtures(fixtures)
    third = run_stage("incremental")
    logs3 = "\n".join(third.get("logLines", []))
    diag3 = third.get("diagnostics", {})
    names = third.get("queueNames", [])
    if third.get("queueCount") != 3 or any("Charlie" in n for n in names):
        raise AssertionError(f"incremental queue mismatch: {third.get('queueCount')} {names}")
    if diag3.get("indexReused") != 1:
        raise AssertionError(f"incremental reused count mismatch: {diag3}")
    if diag3.get("contentReads", 0) != 2 or diag3.get("archiveOpens") != 2:
        raise AssertionError(f"incremental content reads should be exactly the 2 changed archives: {diag3}")
    for marker in ("Analyses reused from index: 1.", "New files: 1.", "Modified files: 1.",
                   "Removed files: 1", mutation["removed"], "Analyzing new or modified files: 2.",
                   f"Analyzing: {mutation['modified']} (modified)",
                   f"Analyzing: {mutation['new']} (new)",
                   "Media identification:", mutation["serial"], "Analysis index updated.",
                   "Application idle."):
        if marker not in logs3:
            raise AssertionError(f"incremental log missing marker {marker!r}: {logs3[:3000]}")
    if third.get("indexCount") != 3:
        raise AssertionError(f"incremental index count mismatch: {third.get('indexCount')}")
    persisted = json.loads(index_path.read_text(encoding="utf-8"))
    paths = [e.get("p", "") for e in persisted.get("e", [])]
    if any("Charlie" in p for p in paths) or not any("Delta" in p for p in paths) \
            or persisted.get("v") != 1 or not persisted.get("a"):
        raise AssertionError(f"persisted index content mismatch: {paths}")
    return (f"reopen reused 3 with 0 content reads/0 rewrite; incremental fixture change "
            f"reused=1 new=1 modified=1 removed=1, changed reads={diag3.get('contentReads')}, "
            f"index={third.get('indexCount')} entries")


@common.test("p162_ui_close_during_analysis_cancels", "ui-smoke",
             "Closing while startup queue analysis is active cancels it, leaves no index/partial temp file "
             "and exits promptly", 120)
def ui_close_analysis(ctx):
    work = ctx.test_dir("p162_close")
    fixtures = p162_fixtures.build_many_archives(work / "fixtures", 150)
    output = work / "output"
    output.mkdir(parents=True, exist_ok=True)
    data_root = work / "data"
    p162_fixtures.write_preferences(data_root, str(fixtures), str(output))
    report = work / "close.json"
    rc = _desktop(ctx, ["--p162-close-analysis-test", str(report)], data_root, timeout=60)
    if rc != 0 or not report.is_file():
        raise AssertionError(f"close-analysis report missing rc={rc}")
    data = json.loads(report.read_text(encoding="utf-8"))
    if data.get("passed") is not True or data.get("wasAnalyzing") is not True:
        raise AssertionError(f"close during analysis not captured: {data}")
    index_path = data_root / "DiscForge CHD" / "analysis-index.json"
    leftovers = list((data_root / "DiscForge CHD").glob(".analysis-index.json.*.tmp")) \
        if (data_root / "DiscForge CHD").exists() else []
    if index_path.exists() or leftovers:
        raise AssertionError(f"canceled analysis persisted index/partials: index={index_path.exists()} "
                             f"tmp={[p.name for p in leftovers]}")
    return (f"closed during active analysis in {data.get('closeMs')}ms; no index or atomic temp persisted; "
            f"research queue items={data.get('queueCount')}")


@common.test("p162_gate_coverage_restored", "unit",
             "Historical DEV gate reduction 37->35 explained; full historical coverage restored plus P1.6.2 "
             "checks in validator/evidence", 60)
def gate_coverage(ctx):
    validator = (ctx.repo / "BuildTools/Tests/validate_dev.py").read_text(encoding="utf-8")
    required = [
        "p13_cancel_latency_evidence_historical", "p13_compatibility_matrix_evidence_historical",
        "p13_residual_cleanup_evidence_historical", "p15_adversarial_review_converged",
        "p15_ui_smoke_evidence", "p16_changelog_evidence", "p16_documentation_consolidated",
        "p15_p16_historical_gate_preserved", "p162_index_reuse_real_validation",
        "p162_ui_evidence", "p162_gate_coverage_restored",
    ]
    missing = [name for name in required if name not in validator]
    if missing:
        raise AssertionError(f"validate_dev missing restored/P162 checks: {missing}")
    analysis = ctx.repo / "specs/010-p162-idle-index-auto-lookup/analysis.md"
    if not analysis.is_file():
        raise AssertionError("missing P1.6.2 gate coverage investigation analysis.md")
    text = analysis.read_text(encoding="utf-8")
    for marker in ("37", "35", "p13_cancel_latency_evidence_historical",
                   "p15_ui_smoke_evidence", "p16_changelog_evidence"):
        if marker not in text:
            raise AssertionError(f"gate investigation missing marker {marker}")
    historical_path = ctx.repo / "versions/DEV/p15-p16/dev-gate-report.json"
    if not historical_path.is_file():
        raise common.TestBlocked("local historical P1.5/P1.6 gate report not present (ignored under versions/DEV)")
    historical = json.loads(historical_path.read_text(encoding="utf-8"))
    if len(historical.get("checks", {})) != 37:
        raise AssertionError(f"historical gate check count changed: {len(historical.get('checks', {}))}")
    return "37 historical checks preserved; 7 consolidated checks restored + P1.6.2 evidence checks added"


@common.test("p162_docs_changelog_evidence", "unit",
             "EN/PT docs updated for P1.6.2 persistent index/idle/auto lookup, changelog remains single 10-topic "
             "2.7.0 DEV entry, p162 evidence and Spec Kit/adversarial artifacts with compliance blockers",
             60)
def docs_evidence(ctx):
    for rel, markers in {
        "README.md": ("analysis index", "idle", "automatic"),
        "docs/pt-BR/README.md": ("índice", "ocios", "automática"),
        "USER-GUIDE.txt": ("analysis index", "unchanged", "automatic"),
        "docs/pt-BR/USER-GUIDE.txt": ("índice de análise", "inalterad", "automática"),
    }.items():
        p = ctx.repo / rel
        if not p.is_file():
            raise AssertionError(f"missing documentation {rel}")
        low = p.read_text(encoding="utf-8").lower()
        for marker in markers:
            if marker.lower() not in low:
                raise AssertionError(f"{rel} missing P1.6.2 documentation marker: {marker}")
    comp = json.loads((ctx.repo / "fontes/licenses/COMPONENTS.json").read_text(encoding="utf-8"))
    if comp.get("complianceStatus") != "cleared":
        raise AssertionError("compliance status is not objectively cleared")
    spec = ctx.repo / "specs/010-p162-idle-index-auto-lookup"
    for name in ("spec.md", "plan.md", "research.md", "data-model.md", "tasks.md",
                 "analysis.md", "convergence.md", "quickstart.md", "review-round1.md",
                 "review-round2.md", "checklists/requirements.md", "context.txt"):
        if not (spec / name).is_file():
            raise AssertionError(f"missing spec artifact {name}")
    ctx_text = (spec / "context.txt").read_text(encoding="utf-8").strip()
    if not (0 < len(ctx_text) <= 500):
        raise AssertionError(f"context length invalid: {len(ctx_text)}")
    conv = (spec / "convergence.md").read_text(encoding="utf-8")
    if not all(t in conv for t in ("P0=0", "P1=0", "P2=0", "P3=0", "CONVERGED")):
        raise AssertionError("adversarial convergence not documented")
    evidence = ctx.repo / "versions/DEV/p162"
    if not evidence.is_dir():
        raise common.TestBlocked("local P1.6.2 evidence directory not present (ignored under versions/DEV)")
    for name in ("docs-check.json", "changelog-check.json", "evidence-manifest.json",
                 "real-validation.json", "ui-evidence.json", "gate-coverage.json"):
        if not (evidence / name).is_file():
            raise AssertionError(f"missing P1.6.2 evidence {name}")
    cl = json.loads((evidence / "changelog-check.json").read_text(encoding="utf-8"))
    if cl.get("passed") is not True or len(cl.get("entries", {})) != 2 \
            or any(v.get("topicCount") != 10 for v in cl["entries"].values()):
        raise AssertionError(f"changelog evidence invalid: {cl}")
    return "P1.6.2 docs/changelog/evidence/Spec Kit/adversarial convergence present; objective compliance cleared"
