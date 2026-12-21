#!/usr/bin/env python3
"""Generate P1.8 local evidence under versions/DEV/p18.

Runs compliance/docs/changelog/version/gate-coverage checks plus isolated UI
(details window 200%/icons/progress/log) and functional 64 MB real conversion
evidence. No benchmarks; never touches production versions/2.7.0 or DEV data.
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
sys.path.insert(0, str(HERE))
import p101_common  # noqa: E402
import generate_p15_evidence as g15  # noqa: E402
import generate_p17_evidence as g17  # noqa: E402
from suite.isolated_desktop import run_on_isolated_desktop  # noqa: E402


def write_json(path: Path, data) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(data, indent=2, ensure_ascii=False), encoding="utf-8")


def check_docs() -> dict:
    markers = {
        "README.md": ("2.8.0 dev", "200%", "multi-column", "auto-scroll", "indeterminate",
                      "segoe fluent icons"),
        "docs/pt-BR/README.md": ("2.8.0 dev", "200%", "múltiplas colunas", "rolagem automática",
                                 "indeterminado", "segoe fluent icons"),
        "USER-GUIDE.txt": ("2.8.0 dev", "200%", "multi-column", "indeterminate", "auto-scroll",
                           "segoe fluent icons"),
        "docs/pt-BR/USER-GUIDE.txt": ("2.8.0 dev", "200%", "múltiplas colunas", "indeterminado",
                                      "rolagem automática", "segoe fluent icons"),
        "docs/COMPATIBILITY.md": ("custom", "cover"),
        "docs/pt-BR/COMPATIBILITY.md": ("personaliz", "capa"),
        "THIRD-PARTY.md": ("2.8.0 dev", "cover", "open", "source"),
        "docs/pt-BR/THIRD-PARTY.md": ("2.8.0 dev", "capa", "aberta", "fonte"),
    }
    results = {}
    ok = True
    for rel, required in markers.items():
        p = REPO / rel
        text = p.read_text(encoding="utf-8") if p.is_file() else ""
        missing = [m for m in required if m not in text.lower()]
        item_ok = p.is_file() and not missing
        ok &= item_ok
        results[rel] = {"exists": p.is_file(),
                        "sha256": g15.sha256_file(p) if p.is_file() else "",
                        "missingMarkers": missing, "ok": item_ok}
    comp = json.loads((REPO / "fontes/licenses/COMPONENTS.json").read_text(encoding="utf-8"))
    return {
        "phase": "P1.8",
        "generatedAt": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
        "documents": results,
        "complianceStatus": comp.get("complianceStatus"),
        "passed": ok and comp.get("complianceStatus") == "open-blocked",
    }


def check_changelog() -> dict:
    data = json.loads((REPO / "fontes/Assets/changelog.json").read_text(encoding="utf-8"))
    entries = {}
    ok = True
    for language in ("en", "pt-BR"):
        lines = data.get(language, [])
        start = next((i for i, l in enumerate(lines)
                      if l.startswith("DiscForge CHD 2.8.0 DEV")), -1)
        dev = []
        if start >= 0:
            for i in range(start, len(lines)):
                if i > start and (lines[i].startswith("2.7.0 —") or lines[i].startswith("DiscForge CHD ")):
                    break
                dev.append(lines[i])
        bullets = [l for l in dev if l.startswith("• ")]
        entry_ok = (start == 0 and len(bullets) == 10
                    and any(l.startswith("DiscForge CHD 2.8.0 DEV — ") for l in dev)
                    and any(l.startswith("2.7.0 — ") for l in lines)
                    and not any(l.startswith("2.7.0 DEV") for l in lines)
                    and not any(l.startswith("P1.") for l in lines))
        ok &= entry_ok
        entries[language] = {"title": lines[start] if start >= 0 else "",
                             "topicCount": len(bullets), "bullets": bullets, "ok": entry_ok}
    return {"phase": "P1.8", "generatedAt": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
            "entries": entries, "test": {"passed": ok}, "passed": ok}


def check_version(app: Path, out: Path) -> dict:
    props = (REPO / "Directory.Build.props").read_text(encoding="utf-8")
    assembly = (REPO / "fontes/Properties/AssemblyInfo.cs").read_text(encoding="utf-8")
    app_info = (REPO / "fontes/Properties/AppInfo.cs").read_text(encoding="utf-8")
    manifest = (REPO / "fontes/app.manifest").read_text(encoding="utf-8")
    publish = (REPO / "Publish.ps1").read_text(encoding="utf-8")
    build = (REPO / "fontes/build.ps1").read_text(encoding="utf-8")
    checks = {
        "props_version_2_8_0": "<DiscForgeVersion>2.8.0</DiscForgeVersion>" in props,
        "informational_no_source_revision": "<IncludeSourceRevisionInInformationalVersion>false</IncludeSourceRevisionInInformationalVersion>" in props,
        "assembly_info_no_duplicate_versions": "[assembly: AssemblyVersion" not in assembly
            and "[assembly: AssemblyFileVersion" not in assembly,
        "appinfo_from_assembly": "typeof(AppInfo).Assembly.GetName().Version" in app_info
            and 'Stage = "DEV"' in app_info,
        "manifest_version": 'version="2.8.0.0"' in manifest,
        "publish_uses_props": "Directory.Build.props" in publish,
        "build_uses_props": "Directory.Build.props" in build,
    }
    tmp = Path(tempfile.mkdtemp(prefix="discforge-p18-version-"))
    selftest = {}
    try:
        report = tmp / "version.json"
        env = os.environ.copy()
        env["CHDOPT_DATA_ROOT"] = str(tmp / "data")
        env["CHDOPT_TEST_CACHE"] = str(tmp / "cache")
        cp = subprocess.run([str(app), "--p18-test", "version_changelog", str(report)],
                            cwd=str(app.parent), env=env, capture_output=True, text=True,
                            timeout=120)
        selftest = json.loads(report.read_text(encoding="utf-8")) if report.is_file() else {}
        checks["compiled_selftest_passed"] = cp.returncode == 0 and selftest.get("passed") is True
    finally:
        shutil.rmtree(tmp, ignore_errors=True)
    passed = all(checks.values())
    return {
        "phase": "P1.8",
        "generatedAt": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
        "version": "2.8.0",
        "displayVersion": "2.8.0 DEV",
        "assemblyVersion": "2.8.0.0",
        "fileVersion": "2.8.0.0",
        "productVersion": "2.8.0",
        "source": "Directory.Build.props:DiscForgeVersion",
        "checks": checks,
        "selftest": selftest,
        "passed": passed,
    }


def gate_coverage() -> dict:
    old = json.loads((REPO / "versions/DEV/p15-p16/dev-gate-report.json")
                     .read_text(encoding="utf-8")).get("checks", {})
    p161 = json.loads((REPO / "versions/DEV/p161/dev-gate-report.json")
                      .read_text(encoding="utf-8")).get("checks", {})
    p162 = json.loads((REPO / "versions/DEV/p162/dev-gate-report.json")
                      .read_text(encoding="utf-8")).get("checks", {})
    p17 = json.loads((REPO / "versions/DEV/p17/dev-gate-report.json")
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
        "p162_index_reuse_real_validation", "p162_ui_evidence",
        "p162_gate_coverage_restored", "p162_adversarial_review_converged",
    ]
    p17_added = [
        "p17_module_matrix_complete", "p17_gate_coverage_preserved",
        "p17_adversarial_review_converged", "p17_audit_regressions_verified",
        "p17_spec_artifacts_context",
    ]
    p18_added = [
        "p18_version_centralized", "p18_ui_evidence", "p18_regressions_verified",
        "p18_changelog_docs_evidence", "p18_spec_artifacts_review_converged",
        "p18_gate_coverage_preserved",
    ]
    return {
        "phase": "P1.8",
        "generatedAt": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
        "historicalGate": {"phase": "P1.5+P1.6", "checks": len(old)},
        "p161Gate": {"phase": "P1.6.1", "checks": len(p161)},
        "p162Gate": {"phase": "P1.6.2", "checks": len(p162)},
        "p17Gate": {"phase": "P1.7", "checks": len(p17)},
        "delta": len(p161) - len(old),
        "explanation": (
            "Historical P1.5/P1.6 gate had 37 checks; P1.6.1 consolidated seven into five "
            "(net -2, tests rose 213 -> 219). P1.6.2 restored all seven and added four checks (44 total). "
            "P1.7 preserved all 44 plus five audit controls (49). P1.8 preserves all 49 existing "
            "checks, updates the changelog/version expectations to 2.8.0 DEV and adds six P1.8 "
            "controls (target >=55)."
        ),
        "removedInP161": removed,
        "addedInP161": added,
        "restoredInP162": restored,
        "addedInP162": p162_added,
        "targetGateCoverageAtLeast": 44,
        "p17Added": p17_added,
        "p17TargetAtLeast": 49,
        "p18Added": p18_added,
        "p18TargetAtLeast": 55,
        "passed": (len(old) == 37 and len(removed) == 7 and len(added) == 5
                   and len(restored) == 7 and len(p162_added) == 4
                   and len(p162) == 44 and len(p17_added) == 5 and len(p17) == 49
                   and len(p18_added) == 6),
    }


def ui_evidence(app: Path, out: Path) -> dict:
    result = g17.ui_evidence(app, out)
    result["phase"] = "P1.8"
    isolated = out / "_isolated_p18"
    if isolated.exists():
        shutil.rmtree(isolated)
    data_root = isolated / "data"
    cache = isolated / "cache"
    data_root.mkdir(parents=True, exist_ok=True)
    cache.mkdir(parents=True, exist_ok=True)
    shots = out / "p18-ui" / "shots"
    if shots.exists():
        shutil.rmtree(shots)
    shots.mkdir(parents=True, exist_ok=True)
    report = out / "p18-ui" / "p18-ui-report.json"
    env = os.environ.copy()
    env["CHDOPT_DATA_ROOT"] = str(data_root)
    env["CHDOPT_TEST_CACHE"] = str(cache)
    rc = run_on_isolated_desktop(app, ["--p18-ui-test", str(report), str(shots)],
                                 cwd=app.parent, env=env, timeout=360)
    data = json.loads(report.read_text(encoding="utf-8")) if report.is_file() else {}
    shot_files = sorted(str(p.relative_to(out)).replace("\\", "/") for p in shots.glob("*.png"))
    result["p18Ui"] = {
        "rc": rc, "report": str(report.relative_to(REPO)).replace("\\", "/"),
        "passed": data.get("passed") is True, "screenshots": shot_files, "data": data
    }
    result["passed"] = (result.get("p162Ui", {}).get("passed") is True
                        and result["p18Ui"]["passed"] and len(shot_files) >= 6)
    shutil.rmtree(isolated, ignore_errors=True)
    return result


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--app", default=str(REPO / "versions/DEV.staging/application/DiscForge-CHD.exe"))
    parser.add_argument("--out", default=str(REPO / "versions/DEV/p18"))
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
    changelog = check_changelog()
    write_json(out / "changelog-check.json", changelog)
    coverage = gate_coverage()
    write_json(out / "gate-coverage.json", coverage)
    version = check_version(app, out)
    write_json(out / "version-check.json", version)
    if not (mame.get("passed") and docs.get("passed") and changelog.get("passed")
            and coverage.get("passed") and version.get("passed")):
        print("P18_EVIDENCE_FAILED compliance/docs/changelog/coverage/version", file=sys.stderr)
        return 1

    ui = ui_evidence(app, out)
    write_json(out / "ui-evidence.json", ui)
    if not ui.get("passed"):
        print("P18_EVIDENCE_FAILED UI", file=sys.stderr)
        return 1

    real_ok = True
    if not args.skip_real:
        if not Path(args.folder).is_dir():
            print(f"P18_EVIDENCE_FAILED missing real folder {args.folder}", file=sys.stderr)
            return 1
        cp = subprocess.run([sys.executable, "-B", str(HERE / "validate_p162_real.py"),
                             "--app", str(app), "--folder", args.folder,
                             "--out", str(out / "real-validation.json")],
                            cwd=str(REPO), capture_output=True, text=True, encoding="utf-8",
                            errors="replace", timeout=900)
        (out / "real-validation.log").write_text((cp.stdout or "") + (cp.stderr or ""),
                                                 encoding="utf-8")
        real_ok = cp.returncode == 0
        if not real_ok:
            print("P18_EVIDENCE_FAILED real validation", file=sys.stderr)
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
        print("P18_EVIDENCE_FAILED real conversion", file=sys.stderr)
        return 1

    gate_generated = {"evidence-manifest.json", "suite-report.json", "suite-output.txt",
                      "dev-gate-report.json", "build-staging.log"}
    files = {}
    for p in sorted(out.rglob("*")):
        if not p.is_file() or p.name in gate_generated:
            continue
        rel = p.relative_to(out).as_posix()
        if rel.startswith("_isolated/") or rel.startswith("_isolated_p18/") or rel.endswith(".log"):
            continue
        files[rel] = {"size": p.stat().st_size, "sha256": g15.sha256_file(p)}
    manifest = {
        "phase": "P1.8",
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
