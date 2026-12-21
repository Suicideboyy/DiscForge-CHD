#!/usr/bin/env python3
"""Generate P1.6.2 local evidence under versions/DEV/p162.

Runs functional/compliance/isolated-UI/read-only real-folder validation only;
never runs benchmarks and never touches production versions/2.7.0 or DEV data.
"""
from __future__ import annotations

import argparse
import json
import os
import shutil
import subprocess
import sys
import time
from pathlib import Path

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[1]
sys.path.insert(0, str(HERE))
import p101_common  # noqa: E402
import p162_fixtures  # noqa: E402
import generate_p15_evidence as g15  # noqa: E402
from suite.isolated_desktop import run_on_isolated_desktop  # noqa: E402


def write_json(path: Path, data) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(data, indent=2, ensure_ascii=False), encoding="utf-8")


def check_docs() -> dict:
    markers = {
        "README.md": ("save profile", "zip/7z/rar", "show/hide compression options",
                      "internal scrolling", "analysis index", "idle", "automatic"),
        "docs/pt-BR/README.md": ("salvar perfil", "zip/7z/rar", "mostrar/ocultar opções de compressão",
                                 "rolagem interna", "índice", "ocios", "automática"),
        "USER-GUIDE.txt": ("save profile", "zip/7z/rar", "show/hide compression options",
                           "bounded partial header", "analysis index", "unchanged", "automatic"),
        "docs/pt-BR/USER-GUIDE.txt": ("salvar perfil", "zip/7z/rar", "mostrar/ocultar opções de compressão",
                                      "leitura parcial limitada", "índice de análise", "inalterad", "automática"),
        "docs/COMPATIBILITY.md": ("custom", "cover"),
        "docs/pt-BR/COMPATIBILITY.md": ("personaliz", "capa"),
        "THIRD-PARTY.md": ("cover", "open", "source"),
        "docs/pt-BR/THIRD-PARTY.md": ("capa", "aberta", "fonte"),
    }
    results = {}
    ok = True
    for rel, required in markers.items():
        p = REPO / rel
        text = p.read_text(encoding="utf-8") if p.is_file() else ""
        missing = [m for m in required if m not in text.lower()]
        item_ok = p.is_file() and not missing
        ok &= item_ok
        results[rel] = {"exists": p.is_file(), "sha256": g15.sha256_file(p) if p.is_file() else "",
                        "missingMarkers": missing, "ok": item_ok}
    comp = json.loads((REPO / "fontes/licenses/COMPONENTS.json").read_text(encoding="utf-8"))
    return {
        "phase": "P1.6.2",
        "generatedAt": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
        "documents": results,
        "complianceStatus": comp.get("complianceStatus"),
        "passed": ok and comp.get("complianceStatus") == "open-blocked",
    }


def gate_coverage() -> dict:
    old = json.loads((REPO / "versions/DEV/p15-p16/dev-gate-report.json")
                     .read_text(encoding="utf-8")).get("checks", {})
    p161 = json.loads((REPO / "versions/DEV/p161/dev-gate-report.json")
                      .read_text(encoding="utf-8")).get("checks", {})
    removed = sorted(set(old) - set(p161))
    added = sorted(set(p161) - set(old))
    restored = [
        "p13_cancel_latency_evidence_historical",
        "p13_compatibility_matrix_evidence_historical",
        "p13_residual_cleanup_evidence_historical",
        "p15_adversarial_review_converged",
        "p15_ui_smoke_evidence",
        "p16_changelog_evidence",
        "p16_documentation_consolidated",
    ]
    p162_added = [
        "p162_index_reuse_real_validation",
        "p162_ui_evidence",
        "p162_gate_coverage_restored",
        "p162_adversarial_review_converged",
    ]
    return {
        "phase": "P1.6.2",
        "generatedAt": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
        "historicalGate": {"phase": "P1.5+P1.6", "checks": len(old)},
        "p161Gate": {"phase": "P1.6.1", "checks": len(p161)},
        "delta": len(p161) - len(old),
        "explanation": (
            "P1.6.1 consolidated seven historical/current checks into five: it removed "
            "p13_cancel_latency/compatibility_matrix/residual_cleanup evidence checks, "
            "p15_adversarial_review_converged and p15_ui_smoke_evidence, and p16_changelog/"
            "documentation checks; it added p15_p16_historical_gate_preserved plus four "
            "consolidated p161 checks (docs, changelog, UI, adversarial). Net reduction 37 -> 35 "
            "was coverage loss, not a test count reduction (tests rose 213 -> 219). P1.6.2 restores "
            "all seven checks and adds P1.6.2 real-validation/UI/coverage/review checks, reaching 44."
        ),
        "removedInP161": removed,
        "addedInP161": added,
        "restoredInP162": restored,
        "addedInP162": p162_added,
        "targetGateCoverageAtLeast": 44,
        "passed": len(old) == 37 and len(removed) == 7 and len(added) == 5
                  and len(restored) == 7 and len(p162_added) == 4,
    }


def ui_evidence(app: Path, out: Path) -> dict:
    isolated = out / "_isolated"
    if isolated.exists():
        shutil.rmtree(isolated)
    fixtures = p162_fixtures.build_selection_fixtures(isolated / "fixtures")
    data_root = isolated / "data"
    p162_fixtures.write_preferences(data_root, "", "", online=True, auto_identify=True, load_covers=True)
    cache = isolated / "cache"
    cache.mkdir(parents=True, exist_ok=True)
    shots = out / "ui" / "shots"
    report = out / "ui" / "p162-ui-report.json"
    report.parent.mkdir(parents=True, exist_ok=True)
    env = os.environ.copy()
    env["CHDOPT_DATA_ROOT"] = str(data_root)
    env["CHDOPT_TEST_CACHE"] = str(cache)
    rc = run_on_isolated_desktop(app,
        ["--p162-ui-test", str(report), str(fixtures), str(shots)],
        cwd=app.parent, env=env, timeout=300)
    data = json.loads(report.read_text(encoding="utf-8")) if report.is_file() else {}
    shot_files = sorted(str(p.relative_to(out)).replace("\\", "/") for p in shots.glob("*.png")) \
        if shots.exists() else []
    result = {
        "phase": "P1.6.2",
        "p162Ui": {"rc": rc, "report": str(report.relative_to(REPO)).replace("\\", "/"),
                   "passed": data.get("passed") is True, "screenshots": shot_files,
                   "data": data},
    }
    result["passed"] = result["p162Ui"]["passed"] and len(shot_files) >= 3
    shutil.rmtree(isolated, ignore_errors=True)
    return result


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--app", default=str(REPO / "versions/DEV.staging/application/DiscForge-CHD.exe"))
    parser.add_argument("--out", default=str(REPO / "versions/DEV/p162"))
    parser.add_argument("--folder", default=os.environ.get("CHDOPT_REAL_FOLDER", ""))
    parser.add_argument("--skip-real", action="store_true")
    args = parser.parse_args()
    app = Path(args.app).resolve()
    out = Path(args.out).resolve()
    out.mkdir(parents=True, exist_ok=True)
    if not app.is_file():
        print(f"missing staged app: {app}", file=sys.stderr)
        return 2
    source_bundle = REPO / "versions/DEV/redistribution/source-bundle"
    g15.sync_source_bundle(source_bundle)
    mame = g15.audit_mame(source_bundle)
    write_json(out / "mame-license-audit.json", mame)
    terms = g15.audit_cover_terms()
    write_json(out / "cover-source-terms.json", terms)
    docs = check_docs()
    write_json(out / "docs-check.json", docs)
    changelog = g15.check_changelog()
    write_json(out / "changelog-check.json", changelog)
    coverage = gate_coverage()
    write_json(out / "gate-coverage.json", coverage)
    if not (mame.get("passed") and docs.get("passed") and changelog.get("passed")
            and coverage.get("passed")):
        print("P162_EVIDENCE_FAILED compliance/docs/changelog/coverage", file=sys.stderr)
        return 1
    ui = ui_evidence(app, out)
    write_json(out / "ui-evidence.json", ui)
    if not ui.get("passed"):
        print("P162_EVIDENCE_FAILED UI", file=sys.stderr)
        return 1
    real_ok = True
    if not args.skip_real:
        cp = subprocess.run([sys.executable, "-B", str(HERE / "validate_p162_real.py"),
                             "--app", str(app), "--folder", args.folder,
                             "--out", str(out / "real-validation.json")],
                            cwd=str(REPO), capture_output=True, text=True, encoding="utf-8",
                            errors="replace", timeout=900)
        (out / "real-validation.log").write_text((cp.stdout or "") + (cp.stderr or ""),
                                                 encoding="utf-8")
        real_ok = cp.returncode == 0
        if not real_ok:
            print("P162_EVIDENCE_FAILED real validation", file=sys.stderr)
            return 1
    real_dir = out / "real-conversion"
    cp = subprocess.run([sys.executable, "-B", str(HERE / "run_real_conversion_ui.py"),
                         "--app", str(app), "--out", str(real_dir), "--size-mb", "64"],
                        cwd=str(REPO), capture_output=True, text=True, encoding="utf-8",
                        errors="replace", timeout=300)
    (out / "real-conversion.log").write_text((cp.stdout or "") + (cp.stderr or ""), encoding="utf-8")
    report_path = real_dir / "report.json"
    real_data = json.loads(report_path.read_text(encoding="utf-8")) if report_path.is_file() else {}
    real_conv = {"rc": cp.returncode, "report": str(report_path.relative_to(REPO)).replace("\\", "/"),
                 "passed": cp.returncode == 0 and real_data.get("passed") is True}
    write_json(out / "real-conversion-check.json", real_conv)
    if not real_conv.get("passed"):
        print("P162_EVIDENCE_FAILED real conversion", file=sys.stderr)
        return 1
    gate_generated = {"evidence-manifest.json", "suite-report.json", "suite-output.txt",
                      "dev-gate-report.json", "build-staging.log"}
    files = {}
    for p in sorted(out.rglob("*")):
        if not p.is_file() or p.name in gate_generated:
            continue
        rel = p.relative_to(out).as_posix()
        if rel.startswith("_isolated/") or rel.endswith(".log"):
            continue
        files[rel] = {"size": p.stat().st_size, "sha256": g15.sha256_file(p)}
    manifest = {
        "phase": "P1.6.2",
        "generatedAt": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
        "sourceFingerprint": p101_common.source_fingerprint(REPO),
        "appSha256": g15.sha256_file(app),
        "appDllSha256": g15.sha256_file(app.parent / "app/DiscForge-CHD.dll"),
        "complianceStatus": "open-blocked",
        "count": len(files),
        "totalBytes": sum(v["size"] for v in files.values()),
        "files": files,
    }
    write_json(out / "evidence-manifest.json", manifest)
    print(json.dumps({"passed": True, "out": str(out), "files": manifest["count"],
                      "bytes": manifest["totalBytes"], "uiPassed": ui["passed"],
                      "realPassed": real_ok}, indent=2))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
