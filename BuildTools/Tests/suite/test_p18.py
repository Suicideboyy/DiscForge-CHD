"""P1.8 tests: enlarged details window/200% cover, icon audit, global progress
per entry/queue with transitions/pause/cancel/completion, event-driven log
colours/filters/auto-scroll/stages, centralized 2.8.0 version and 2.8.0 DEV
10-topic changelog plus Spec Kit/adversarial/evidence validation."""
from __future__ import annotations

import json
from pathlib import Path

from suite import common
from suite.isolated_desktop import run_on_isolated_desktop

REPO = Path(__file__).resolve().parents[3]


def _self(ctx, case: str, timeout: int = 240) -> dict:
    work = ctx.test_dir("p18_" + case)
    out = work / f"{case}.json"
    cp = ctx.run_app(["--p18-test", case, str(out)], timeout=timeout)
    if not out.is_file():
        raise AssertionError(f"{case}: no report rc={cp.returncode} {(cp.stdout + cp.stderr)[-600:]}")
    data = json.loads(out.read_text(encoding="utf-8"))
    if cp.returncode != 0 or data.get("passed") is not True:
        raise AssertionError(f"{case}: rc={cp.returncode} {data.get('detail')}")
    return data


@common.test("p18_details_icons_self", "unit",
             "Details metadata rows complete/private-free, 200% proportion, multi-column grid thresholds, "
             "Segoe Fluent/MDL2 fallback and DPI-crisp uniform icon slots", 120)
def details_icons(ctx):
    return _self(ctx, "details_icons")["detail"]


@common.test("p18_progress_model_self", "unit",
             "Complete-cycle monotonic progress, integrated queue, success/existing/failed/remaining counts, "
             "indeterminate stages, cancel partial progress and pause/cancel/cleanup speed+ETA clearing", 120)
def progress_model(ctx):
    return _self(ctx, "progress_model")["detail"]


@common.test("p18_progress_engine_self", "integration",
             "Engine GUI_PROGRESS all stages monotonic, legacy Etapa compatibility, pause after current 1/2, "
             "Stop Now cancellation cleanup partial progress", 300)
def progress_engine(ctx):
    return _self(ctx, "progress_engine", 300)["detail"]


@common.test("p18_log_flow_self", "unit",
             "Log STAGE inference and EN/PT textual tags for all processing stages, severity tokens, "
             "filters, dedupe, export and complete file log", 120)
def log_flow(ctx):
    return _self(ctx, "log_flow")["detail"]


@common.test("p18_version_changelog_self", "unit",
             "Centralized version 2.8.0 (AssemblyVersion/FileVersion 2.8.0.0, ProductVersion 2.8.0), visible "
             "2.8.0 DEV label and DiscForge CHD 2.8.0 DEV changelog with 10 EN/PT topics", 120)
def version_changelog(ctx):
    return _self(ctx, "version_changelog")["detail"]


@common.test("p18_ui_details_icons_progress_log", "ui-smoke",
             "Isolated UI: 200% scrollable details window with multi-column metadata/no download, icon audit, "
             "log colors/filters/auto-scroll persist/dynamic stage tags, real conversion monotonic progress "
             "bars/status/telemetry, pause/cancel clearing and screenshots", 360)
def ui_evidence(ctx):
    work = ctx.test_dir("p18_ui")
    data_root = work / "data"
    data_root.mkdir(parents=True, exist_ok=True)
    cache = work / "cache"
    cache.mkdir(parents=True, exist_ok=True)
    shots = work / "shots"
    shots.mkdir(parents=True, exist_ok=True)
    report = work / "report.json"
    env = ctx.env({"CHDOPT_DATA_ROOT": str(data_root), "CHDOPT_TEST_CACHE": str(cache)})
    rc = run_on_isolated_desktop(ctx.app, ["--p18-ui-test", str(report), str(shots)],
                                 cwd=ctx.app_root, env=env, timeout=330)
    if not report.is_file():
        raise AssertionError(f"p18 UI report missing rc={rc}")
    data = json.loads(report.read_text(encoding="utf-8"))
    if data.get("passed") is not True:
        raise AssertionError(f"p18 UI failed rc={rc}: {json.dumps(data, ensure_ascii=False)[:4000]}")
    details = data.get("details", {})
    for key in ("opened", "owner", "title", "zoom200", "multiColumn", "scrollable",
                "fitRemoved", "escape", "noDownload", "screenshot", "narrowColumns", "closed"):
        if details.get(key) is not True:
            raise AssertionError(f"p18 details flag {key} not true: {details}")
    icons = data.get("icons", {})
    if icons.get("symbolIcons") != 0 or icons.get("malformed") != 0 or icons.get("appIcons", 0) < 12 \
            or not icons.get("nav") or not icons.get("actions") or not icons.get("final"):
        raise AssertionError(f"p18 icon audit mismatch: {icons}")
    log = data.get("log", {})
    for key in ("colors", "tokens", "filterErrors", "filterWarnings", "scrollable",
                "autoScrollOffPersisted", "keptReading", "autoScrollOnPersisted",
                "autoScrollLatest", "dynamic"):
        if log.get(key) is not True:
            raise AssertionError(f"p18 log flag {key} not true: {log}")
    prog = data.get("progress", {})
    for key in ("monotonic", "done", "barsDone", "details", "output", "capturedDuring",
                "pauseActive", "pauseCleared", "pauseStatus", "pauseCompletedCurrent",
                "cancelActive", "cancelCleared", "cancelStatus", "cancelProgress",
                "cancelTelemetry", "cancelCleanup"):
        if prog.get(key) is not True:
            raise AssertionError(f"p18 progress flag {key} not true: {prog}")
    if data.get("changelogTopics") != 10 or data.get("versionUi") is not True:
        raise AssertionError(f"p18 changelog/version UI mismatch: topics={data.get('changelogTopics')}")
    shot_files = sorted(shots.glob("*.png"))
    names = {p.name for p in shot_files}
    for required in ("p18-details-window.png", "p18-log.png", "p18-progress-conversion.png",
                     "p18-progress-paused.png", "p18-progress-cancelled.png", "p18-changelog.png"):
        if required not in names:
            raise AssertionError(f"missing P1.8 UI screenshot {required}: {sorted(names)}")
    if len(shot_files) < 6 or any(p.stat().st_size < 5000 for p in shot_files):
        raise AssertionError(f"P1.8 UI screenshots missing/empty: {[(p.name, p.stat().st_size) for p in shot_files]}")
    return (f"details 200%/multi-column/no download; icons={icons.get('appIcons')} font={icons.get('font')} "
            f"0 malformed; log colors/stages/auto-scroll persisted; progress stages={prog.get('stages')} "
            f"pause/cancel/completion; {len(shot_files)} screenshots; timing={data.get('timingMs')}ms")


@common.test("p18_gate_coverage_preserved", "unit",
             "All 49 P1.7 gate checks preserved plus P1.8 controls in validator and p18 gate coverage", 60)
def gate_coverage(ctx):
    validator = (ctx.repo / "BuildTools/Tests/validate_dev.py").read_text(encoding="utf-8")
    required = [
        "p18_version_centralized", "p18_ui_evidence", "p18_regressions_verified",
        "p18_changelog_docs_evidence", "p18_spec_artifacts_review_converged",
        "p18_gate_coverage_preserved",
    ]
    missing = [name for name in required if name not in validator]
    if missing:
        raise AssertionError(f"validate_dev missing P1.8 checks: {missing}")
    p17 = ctx.repo / "versions/DEV/p17/dev-gate-report.json"
    coverage_path = ctx.repo / "versions/DEV/p18/gate-coverage.json"
    if not p17.is_file() or not coverage_path.is_file():
        raise common.TestBlocked("local P1.7/P1.8 gate evidence not present (ignored under versions/DEV)")
    p17_data = json.loads(p17.read_text(encoding="utf-8"))
    if p17_data.get("overall") != "PASS" or len(p17_data.get("checks", {})) != 49:
        raise AssertionError(f"historical P1.7 gate changed: {p17_data.get('overall')} "
                             f"{len(p17_data.get('checks', {}))}")
    coverage = json.loads(coverage_path.read_text(encoding="utf-8"))
    if not (coverage.get("passed") is True
            and coverage.get("p17Gate", {}).get("checks") == 49
            and coverage.get("p18TargetAtLeast", 0) >= 55
            and len(coverage.get("p18Added", [])) >= 6):
        raise AssertionError(f"P1.8 gate coverage mismatch: {coverage}")
    return (f"P1.7 gate 49/49 preserved; P1.8 checks added="
            f"{len(coverage.get('p18Added', []))} target={coverage.get('p18TargetAtLeast')}")


@common.test("p18_docs_version_spec_review_evidence", "unit",
             "Centralized 2.8.0 version across props/scripts/manifest, EN/PT docs, 2.8.0 DEV 10-topic "
             "changelog preserving stable 2.7.0 history, Spec Kit/adversarial artifacts, hash-linked p18 "
             "evidence and objective compliance cleared", 60)
def docs_spec_evidence(ctx):
    props = (ctx.repo / "Directory.Build.props").read_text(encoding="utf-8")
    assembly = (ctx.repo / "fontes/Properties/AssemblyInfo.cs").read_text(encoding="utf-8")
    app_info = (ctx.repo / "fontes/Properties/AppInfo.cs").read_text(encoding="utf-8")
    manifest = (ctx.repo / "fontes/app.manifest").read_text(encoding="utf-8")
    publish = (ctx.repo / "Publish.ps1").read_text(encoding="utf-8")
    build = (ctx.repo / "fontes/build.ps1").read_text(encoding="utf-8")
    if "<DiscForgeVersion>2.8.0</DiscForgeVersion>" not in props \
            or "[assembly: AssemblyVersion" in assembly or "[assembly: AssemblyFileVersion" in assembly \
            or "typeof(AppInfo).Assembly.GetName().Version" not in app_info \
            or 'version="2.8.0.0"' not in manifest \
            or "Directory.Build.props" not in publish or "Directory.Build.props" not in build:
        raise AssertionError("centralized versioning mismatch across props/AssemblyInfo/AppInfo/scripts/manifest")

    markers = {
        "README.md": ("2.8.0", "200%", "multi-column", "auto-scroll", "indeterminate",
                      "segoe fluent icons"),
        "docs/pt-BR/README.md": ("2.8.0", "200%", "múltiplas colunas", "rolagem automática",
                                 "indeterminado", "segoe fluent icons"),
        "USER-GUIDE.txt": ("2.8.0", "200%", "multi-column", "indeterminate", "auto-scroll",
                           "segoe fluent icons"),
        "docs/pt-BR/USER-GUIDE.txt": ("2.8.0", "200%", "múltiplas colunas", "indeterminado",
                                      "rolagem automática", "segoe fluent icons"),
        "THIRD-PARTY.md": ("2.8.0", "xlenore"),
        "docs/pt-BR/THIRD-PARTY.md": ("2.8.0", "xlenore"),
    }
    for rel, needed in markers.items():
        p = ctx.repo / rel
        if not p.is_file():
            raise AssertionError(f"missing documentation {rel}")
        low = p.read_text(encoding="utf-8").lower()
        for marker in needed:
            if marker.lower() not in low:
                raise AssertionError(f"{rel} missing P1.8 documentation marker: {marker}")

    changelog = json.loads((ctx.repo / "fontes/Assets/changelog.json").read_text(encoding="utf-8"))
    for lang in ("en", "pt-BR"):
        lines = changelog.get(lang, [])
        if not lines or not lines[0].startswith("DiscForge CHD 2.8.0 — "):
            raise AssertionError(f"changelog {lang} title mismatch: {lines[:1]}")
        stable = next((i for i, l in enumerate(lines) if l.startswith("2.7.0 — ")), -1)
        if stable < 0:
            raise AssertionError(f"changelog {lang} stable 2.7.0 history missing")
        topics = [l for l in lines[:stable] if l.startswith("• ")]
        if len(topics) != 10:
            raise AssertionError(f"changelog {lang} expected 10 topics, got {len(topics)}")
        if any(l.startswith("2.7.0 DEV") for l in lines):
            raise AssertionError(f"changelog {lang} still has provisional 2.7.0 DEV entry")

    comp = json.loads((ctx.repo / "fontes/licenses/COMPONENTS.json").read_text(encoding="utf-8"))
    if comp.get("complianceStatus") != "cleared":
        raise AssertionError("compliance status is not objectively cleared")

    spec = ctx.repo / "specs/012-p18-details-icons-progress-log-version"
    required = ["spec.md", "plan.md", "research.md", "data-model.md", "tasks.md", "analysis.md",
                "convergence.md", "quickstart.md", "review-round1.md", "review-round2.md",
                "checklists/requirements.md", "context.txt"]
    missing = [n for n in required if not (spec / n).is_file()]
    if missing:
        raise AssertionError(f"missing P1.8 spec artifacts: {missing}")
    ctx_text = (spec / "context.txt").read_text(encoding="utf-8").strip()
    if not (0 < len(ctx_text) <= 500):
        raise AssertionError(f"context length invalid: {len(ctx_text)}")
    conv = (spec / "convergence.md").read_text(encoding="utf-8")
    if not all(t in conv for t in ("P0=0", "P1=0", "P2=0", "P3=0", "CONVERGED")):
        raise AssertionError("P1.8 adversarial convergence not documented")

    evidence = ctx.repo / "versions/DEV/p18"
    if not evidence.is_dir():
        raise common.TestBlocked("local P1.8 evidence directory not present (ignored under versions/DEV)")
    for name in ("docs-check.json", "changelog-check.json", "ui-evidence.json",
                 "real-conversion-check.json", "evidence-manifest.json", "gate-coverage.json",
                 "version-check.json", "mame-license-audit.json", "cover-source-terms.json",
                 "real-validation.json"):
        if not (evidence / name).is_file():
            raise AssertionError(f"missing P1.8 evidence {name}")
    cl = json.loads((evidence / "changelog-check.json").read_text(encoding="utf-8"))
    if cl.get("passed") is not True or len(cl.get("entries", {})) != 2 \
            or any(v.get("topicCount") != 10
                   or not v.get("title", "").startswith("DiscForge CHD 2.8.0 DEV")
                   for v in cl.get("entries", {}).values()):
        raise AssertionError(f"changelog evidence invalid: {cl}")
    ver = json.loads((evidence / "version-check.json").read_text(encoding="utf-8"))
    if ver.get("passed") is not True or ver.get("version") != "2.8.0" \
            or ver.get("displayVersion") != "2.8.0 DEV":
        raise AssertionError(f"version evidence invalid: {ver}")
    return (f"version 2.8.0 centralized; docs EN/PT updated; changelog DiscForge CHD 2.8.0 10 topics "
            f"with stable 2.7.0 history; spec/context={len(ctx_text)} chars; p18 evidence preserved; "
            f"objective compliance cleared")
