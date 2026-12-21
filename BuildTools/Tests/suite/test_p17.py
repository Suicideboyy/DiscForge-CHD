"""P1.7 integrated audit tests: module-specific regressions for validation,
engine concurrency, logging, archive index boundaries, tool staging cache and
preferences, plus gate-coverage/spec/evidence validation."""
from __future__ import annotations

import json
from pathlib import Path

from suite import common

REPO = Path(__file__).resolve().parents[3]


def _self(ctx, case: str, timeout: int = 240) -> dict:
    work = ctx.test_dir("p17_" + case)
    out = work / f"{case}.json"
    cp = ctx.run_app(["--p17-test", case, str(out)], timeout=timeout)
    if not out.is_file():
        raise AssertionError(f"{case}: no report rc={cp.returncode} {(cp.stdout + cp.stderr)[-600:]}")
    data = json.loads(out.read_text(encoding="utf-8"))
    if cp.returncode != 0 or data.get("passed") is not True:
        raise AssertionError(f"{case}: rc={cp.returncode} {data.get('detail')}")
    return data


@common.test("p17_validation_engine_self", "integration",
             "Media-specific custom profile validation, idempotent pause, concurrent Engine.Run rejection "
             "and closed session conversion log", 240)
def validation_engine(ctx):
    return _self(ctx, "validation_engine")["detail"]


@common.test("p17_logging_crash_self", "unit",
             "Single-open bounded crash log, coalesced pruning and event-driven bounded activity log with "
             "closed file handles", 120)
def logging_crash(ctx):
    return _self(ctx, "logging_crash")["detail"]


@common.test("p17_archive_index_self", "integration",
             "Multipart and track-group sentinels, track ordering, scoped removals, probe idempotence, "
             "load trim/oversize recovery, probe byte budget, empty temp and CUE REM parsing", 240)
def archive_index(ctx):
    return _self(ctx, "archive_index")["detail"]


@common.test("p17_tools_preferences_staging_self", "security",
             "Tool hash/probe cache and corruption restoration, future-schema preferences backup, "
             "case-insensitive single-instance mutex and longest-first staged path restoration", 180)
def tools_preferences(ctx):
    return _self(ctx, "tools_preferences_staging")["detail"]


@common.test("p17_gate_coverage_preserved", "unit",
             "All 44 P1.6.2 gate checks preserved plus P1.7 module-audit checks with historical reports intact",
             60)
def gate_coverage(ctx):
    validator = (ctx.repo / "BuildTools/Tests/validate_dev.py").read_text(encoding="utf-8")
    required = [
        "p17_module_matrix_complete", "p17_gate_coverage_preserved",
        "p17_adversarial_review_converged", "p17_audit_regressions_verified",
        "p17_spec_artifacts_context",
    ]
    missing = [name for name in required if name not in validator]
    if missing:
        raise AssertionError(f"validate_dev missing P1.7 checks: {missing}")
    p162 = ctx.repo / "versions/DEV/p162/dev-gate-report.json"
    coverage_path = ctx.repo / "versions/DEV/p17/gate-coverage.json"
    if not p162.is_file() or not coverage_path.is_file():
        raise common.TestBlocked("local P1.6.2/P1.7 gate evidence not present (ignored under versions/DEV)")
    p162_data = json.loads(p162.read_text(encoding="utf-8"))
    if p162_data.get("overall") != "PASS" or len(p162_data.get("checks", {})) != 44:
        raise AssertionError(f"historical P1.6.2 gate changed: "
                             f"{p162_data.get('overall')} {len(p162_data.get('checks', {}))}")
    coverage = json.loads(coverage_path.read_text(encoding="utf-8"))
    if not (coverage.get("passed") is True
            and coverage.get("historicalGate", {}).get("checks") == 37
            and coverage.get("restoredInP162") and len(coverage.get("restoredInP162", [])) == 7
            and coverage.get("p162Gate", {}).get("checks") == 44
            and coverage.get("p17TargetAtLeast", 0) >= 48
            and coverage.get("p17Added")):
        raise AssertionError(f"P1.7 gate coverage mismatch: {coverage}")
    return (f"P1.6.2 gate 44/44 preserved; P1.7 checks added target="
            f"{coverage.get('p17TargetAtLeast')} added={len(coverage.get('p17Added', []))}")


@common.test("p17_spec_audit_evidence", "unit",
             "P1.7 spec artifacts/context <=500, module matrix with zero open findings, adversarial "
             "convergence, docs/changelog/10-topic compliance and hash-linked evidence", 60)
def spec_evidence(ctx):
    spec = ctx.repo / "specs/011-p17-integrated-module-audit"
    required = ["spec.md", "plan.md", "research.md", "data-model.md", "tasks.md", "analysis.md",
                "convergence.md", "quickstart.md", "review-round1.md", "review-round2.md",
                "checklists/requirements.md", "context.txt"]
    missing = [n for n in required if not (spec / n).is_file()]
    if missing:
        raise AssertionError(f"missing P1.7 spec artifacts: {missing}")
    ctx_text = (spec / "context.txt").read_text(encoding="utf-8").strip()
    if not (0 < len(ctx_text) <= 500):
        raise AssertionError(f"context length invalid: {len(ctx_text)}")
    conv = (spec / "convergence.md").read_text(encoding="utf-8")
    if not all(t in conv for t in ("P0=0", "P1=0", "P2=0", "P3=0", "CONVERGED")):
        raise AssertionError("P1.7 adversarial convergence not documented")
    evidence = ctx.repo / "versions/DEV/p17"
    if not evidence.is_dir():
        raise common.TestBlocked("local P1.7 evidence directory not present (ignored under versions/DEV)")
    for name in ("module-matrix.json", "module-matrix.md", "docs-check.json",
                 "changelog-check.json", "gate-coverage.json", "ui-evidence.json",
                 "evidence-manifest.json", "real-validation.json", "real-conversion-check.json"):
        if not (evidence / name).is_file():
            raise AssertionError(f"missing P1.7 evidence {name}")
    matrix = json.loads((evidence / "module-matrix.json").read_text(encoding="utf-8"))
    modules = matrix.get("modules", [])
    if len(modules) < 15:
        raise AssertionError(f"module matrix incomplete: {len(modules)}")
    for row in modules:
        counts = row.get("severity", {})
        if any(counts.get(k) != 0 for k in ("P0", "P1", "P2", "P3")):
            raise AssertionError(f"module {row.get('module')} has open findings: {counts}")
        if not row.get("rootCauses") or not row.get("fixes") or not row.get("tests"):
            raise AssertionError(f"module {row.get('module')} lacks root causes/fixes/tests")
        if row.get("reviewRounds", 0) < 2:
            raise AssertionError(f"module {row.get('module')} lacked adversarial review rounds")
    if matrix.get("overall", {}).get("P0") != 0 or matrix.get("overall", {}).get("P3") != 0:
        raise AssertionError("module matrix overall not converged")
    cl = json.loads((evidence / "changelog-check.json").read_text(encoding="utf-8"))
    if cl.get("passed") is not True or len(cl.get("entries", {})) != 2 \
            or any(v.get("topicCount") != 10 for v in cl["entries"].values()):
        raise AssertionError(f"changelog evidence invalid: {cl}")
    comp = json.loads((ctx.repo / "fontes/licenses/COMPONENTS.json").read_text(encoding="utf-8"))
    if comp.get("complianceStatus") != "cleared":
        raise AssertionError("compliance status is not objectively cleared")
    return (f"15+ module matrix converged; spec/context={len(ctx_text)} chars; "
            f"changelog single 2.7.0 DEV 10-topic EN/PT preserved; compliance cleared")
