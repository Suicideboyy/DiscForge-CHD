#!/usr/bin/env python3
"""Generate P1.6.1 local evidence under versions/DEV/p161.

Runs only functional/compliance/isolated-UI checks; never runs benchmarks and
never touches production versions/2.7.0 or versions/DEV/data.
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
import p161_fixtures  # noqa: E402
import generate_p15_evidence as g15  # noqa: E402
from suite.isolated_desktop import run_on_isolated_desktop  # noqa: E402


def write_json(path: Path, data) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(data, indent=2, ensure_ascii=False), encoding="utf-8")


def check_docs() -> dict:
    markers = {
        "README.md": ("save profile", "zip/7z/rar", "show/hide compression options", "internal scrolling"),
        "docs/pt-BR/README.md": ("salvar perfil", "zip/7z/rar", "mostrar/ocultar opções de compressão", "rolagem interna"),
        "USER-GUIDE.txt": ("save profile", "zip/7z/rar", "show/hide compression options", "bounded partial header"),
        "docs/pt-BR/USER-GUIDE.txt": ("salvar perfil", "zip/7z/rar", "mostrar/ocultar opções de compressão", "leitura parcial limitada"),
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
        "phase": "P1.6.1",
        "generatedAt": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
        "documents": results,
        "complianceStatus": comp.get("complianceStatus"),
        "passed": ok and comp.get("complianceStatus") == "open-blocked",
    }


def ui_evidence(app: Path, out: Path) -> dict:
    isolated = out / "_isolated"
    if isolated.exists():
        shutil.rmtree(isolated)
    fixtures = p161_fixtures.build_ui_fixtures(isolated / "fixtures")
    p161_data = isolated / "p161-data"
    p161_fixtures.write_preferences(p161_data)
    smoke_data = isolated / "smoke-data"
    smoke_data.mkdir(parents=True, exist_ok=True)
    cache = isolated / "cache"
    cache.mkdir(parents=True, exist_ok=True)
    shots = out / "ui" / "shots"
    p161_report = out / "ui" / "p161-ui-report.json"
    p161_report.parent.mkdir(parents=True, exist_ok=True)
    env15 = os.environ.copy()
    env15["CHDOPT_DATA_ROOT"] = str(p161_data)
    env15["CHDOPT_TEST_CACHE"] = str(cache)
    rc15 = run_on_isolated_desktop(app,
        ["--p161-ui-test", str(p161_report), str(fixtures), str(shots)],
        cwd=app.parent, env=env15, timeout=300)
    p15_data = json.loads(p161_report.read_text(encoding="utf-8")) if p161_report.is_file() else {}
    env_smoke = os.environ.copy()
    env_smoke["CHDOPT_DATA_ROOT"] = str(smoke_data)
    env_smoke["CHDOPT_TEST_CACHE"] = str(cache)
    smoke_report = out / "ui" / "smoke-report.txt"
    rc_smoke = run_on_isolated_desktop(app, ["--ui-smoke", str(smoke_report)],
                                       cwd=app.parent, env=env_smoke, timeout=280)
    smoke_text = smoke_report.read_text(encoding="utf-8", errors="replace") if smoke_report.is_file() else ""
    smoke_ok = rc_smoke == 0 and bool(smoke_text) and not smoke_text.startswith("FAILURE:")
    p161_shots = sorted(str(p.relative_to(out)).replace("\\", "/") for p in shots.glob("*.png")) \
        if shots.exists() else []
    smoke_shots = sorted(p.name for p in (out / "ui").glob("smoke-report.txt*.png"))
    result = {
        "phase": "P1.6.1",
        "p161Ui": {"rc": rc15, "report": str(p161_report.relative_to(REPO)).replace("\\", "/"),
                   "passed": p15_data.get("passed") is True, "screenshots": p161_shots,
                   "data": p15_data},
        "uiSmoke": {"rc": rc_smoke, "report": str(smoke_report.relative_to(REPO)).replace("\\", "/"),
                    "passed": bool(smoke_ok), "screenshots": smoke_shots},
    }
    result["passed"] = result["p161Ui"]["passed"] and result["uiSmoke"]["passed"] \
        and len(p161_shots) >= 7 and len(smoke_shots) >= 20
    shutil.rmtree(isolated, ignore_errors=True)
    return result


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--app", default=str(REPO / "versions/DEV.staging/application/DiscForge-CHD.exe"))
    parser.add_argument("--out", default=str(REPO / "versions/DEV/p161"))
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
    if not (mame.get("passed") and docs.get("passed") and changelog.get("passed")):
        print("P161_EVIDENCE_FAILED compliance/docs/changelog", file=sys.stderr)
        return 1
    ui = ui_evidence(app, out)
    write_json(out / "ui-evidence.json", ui)
    if not ui.get("passed"):
        print("P161_EVIDENCE_FAILED UI", file=sys.stderr)
        return 1
    real_dir = out / "real-conversion"
    cp = subprocess.run([sys.executable, "-B", str(HERE / "run_real_conversion_ui.py"),
                         "--app", str(app), "--out", str(real_dir), "--size-mb", "64"],
                        cwd=str(REPO), capture_output=True, text=True, encoding="utf-8",
                        errors="replace", timeout=300)
    (out / "real-conversion.log").write_text((cp.stdout or "") + (cp.stderr or ""), encoding="utf-8")
    report_path = real_dir / "report.json"
    real_data = json.loads(report_path.read_text(encoding="utf-8")) if report_path.is_file() else {}
    real = {"rc": cp.returncode, "report": str(report_path.relative_to(REPO)).replace("\\", "/"),
            "passed": cp.returncode == 0 and real_data.get("passed") is True}
    write_json(out / "real-conversion-check.json", real)
    if not real.get("passed"):
        print("P161_EVIDENCE_FAILED real conversion", file=sys.stderr)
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
        "phase": "P1.6.1",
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
                      "realPassed": real["passed"]}, indent=2))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
