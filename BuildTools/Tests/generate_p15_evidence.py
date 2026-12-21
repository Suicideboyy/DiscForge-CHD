#!/usr/bin/env python3
"""Generate P1.5/P1.6 local evidence under versions/DEV/p15-p16.

Runs only functional/compliance/isolated-UI checks; never runs benchmarks and
never touches production versions/2.7.0 or versions/DEV/data.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import os
import shutil
import subprocess
import sys
import tarfile
import tempfile
import time
from pathlib import Path

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[1]
sys.path.insert(0, str(HERE))
import p101_common  # noqa: E402
from suite.isolated_desktop import run_on_isolated_desktop  # noqa: E402


def sha256_file(path: Path) -> str:
    h = hashlib.sha256()
    with Path(path).open("rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def write_json(path: Path, data) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(data, indent=2, ensure_ascii=False), encoding="utf-8")


def audit_mame(source_bundle: Path) -> dict:
    expected_binaries = {
        "fontes/tools/chdman-amd-zen3.exe": (
            "a0ad59cbd71828af97172c0779a37a15166f80e0a8d5c0bb1b7d33be93786122", 3136512),
        "fontes/tools/chdman-x64.exe": (
            "284a40208b1f46f5b25d963d5119bb051848baa803aa95fc678e9ec5d2b4dc54", 2845184),
        "fontes/tools/chd-v4.exe": (
            "8e11a69929a8e833f632d1959b1aae1d2cfcc1d9c4c181473bfd7f2ede6458b0", 4702834),
    }
    binaries = {}
    binary_ok = True
    for rel, (sha, size) in expected_binaries.items():
        p = REPO / rel
        actual_sha = sha256_file(p) if p.is_file() else ""
        actual_size = p.stat().st_size if p.is_file() else -1
        ok = actual_sha == sha and actual_size == size
        binary_ok &= ok
        binaries[rel] = {"sha256": actual_sha, "bytes": actual_size, "expectedSha256": sha,
                         "expectedBytes": size, "ok": ok}
    comp = json.loads((REPO / "fontes/licenses/COMPONENTS.json").read_text(encoding="utf-8"))
    sbom = json.loads((REPO / "fontes/licenses/SBOM.json").read_text(encoding="utf-8"))
    comp_by_file = {c.get("file"): c for c in comp.get("components", []) if c.get("file", "").startswith("fontes/tools/")}
    comp_ok = all(
        comp_by_file.get(rel, {}).get("sha256") == sha and comp_by_file.get(rel, {}).get("bytes") == size
        for rel, (sha, size) in expected_binaries.items())
    sbom_hashes = {}
    for c in sbom.get("components", []):
        for h in c.get("hashes", []):
            if h.get("alg") == "SHA-256":
                sbom_hashes[h["content"]] = c.get("bom-ref")
    sbom_ok = all(sha in sbom_hashes for sha, _ in expected_binaries.values()) \
        and any(c.get("bom-ref") == "chd-v4-wrapper" for c in sbom.get("components", [])) \
        and any(c.get("bom-ref") == "psx-data-center" for c in sbom.get("components", [])) \
        and any(c.get("bom-ref") == "xlenore-ps2-covers" for c in sbom.get("components", [])) \
        and any(c.get("bom-ref") == "xlenore-psx-covers" for c in sbom.get("components", []))

    archive = source_bundle / "sources/MAME-babdfe4c79c631064c0fa7c25fec135add75ad85.tar.gz"
    archive_expected = "5426aca8d17ebf442e333496874df9cd628410b399ad9210a2b37f31d4bf05a4"
    archive_actual = sha256_file(archive) if archive.is_file() else ""
    source_archive_ok = archive_actual == archive_expected and archive.stat().st_size == 216396674 if archive.is_file() else False
    key_expected = {
        "src/tools/chdman.cpp": "509d4beb829e7982b037fd9279058bb3301eb879a55ebe4d4093693ff4f57a74",
        "scripts/src/tools.lua": "61ebcf7f19b8031969caf09d1644c4f88cd502597a3dd4f6ae47dea89bb8e1c8",
        "makefile": "f3ea202acd37bfd19b732c4a61399da09e0a53ddaa692e3e37b4141747b594de",
        "COPYING": "8a103e3ed5855346a1c52dbc6efd1d30bc801a2dfe4f7ab1e1f2d417c43ee440",
    }
    key_hashes = {}
    prefix = "mame-babdfe4c79c631064c0fa7c25fec135add75ad85/"
    if archive.is_file():
        with tarfile.open(archive, "r:gz") as tf:
            for member in tf:
                if not member.isfile():
                    continue
                name = member.name.lstrip("./")
                if name.startswith(prefix):
                    name = name[len(prefix):]
                if name in key_expected:
                    f = tf.extractfile(member)
                    hh = hashlib.sha256()
                    while True:
                        chunk = f.read(1 << 20)
                        if not chunk:
                            break
                        hh.update(chunk)
                    key_hashes[name] = {"sha256": hh.hexdigest(), "expectedSha256": key_expected[name],
                                        "ok": hh.hexdigest() == key_expected[name]}
    key_ok = set(key_hashes) == set(key_expected) and all(v["ok"] for v in key_hashes.values())

    wrapper_src = REPO / "BuildTools/ChdV4/main.cpp"
    wrapper_expected = "47de891fb3f413388f2a0f958071cb8f4cb5ad5e494e24e0375ac3376ddbf65a"
    wrapper_src_sha = sha256_file(wrapper_src)
    wrapper_ok = wrapper_src_sha == wrapper_expected
    wrapper_build = (REPO / "BuildTools/ChdV4/build.ps1").read_text(encoding="utf-8")
    chdman_build = (REPO / "BuildTools/ChdMan/build-chdman.sh").read_text(encoding="utf-8")
    scripts_ok = (
        "babdfe4c79c631064c0fa7c25fec135add75ad85" in chdman_build
        and "-march=znver3" in chdman_build and "-march=x86-64" in chdman_build
        and "TOOLS=1" in chdman_build and "EMULATOR=0" in chdman_build
        and "-flto=auto" in wrapper_build and "'x86-64'" in wrapper_build
        and "'znver3'" in wrapper_build and "-march=$march" in wrapper_build
        and "-DFLAC__NO_DLL" in wrapper_build and "main.cpp" in wrapper_build)
    legacy_absent = not (REPO / "fontes/tools/chdman.exe").exists()
    licenses = sorted(p.name for p in (REPO / "fontes/licenses").glob("MAME-*.txt"))
    license_texts_ok = len(licenses) >= 8 and "MAME-COPYING-babdfe4.txt" in licenses \
        and "MAME-GPL-2.0.txt" in licenses
    source_offer_ok = (source_bundle / "SOURCE-OFFER.md").is_file()
    notice = (REPO / "fontes/licenses/MAME-NOTICE.txt").read_text(encoding="utf-8")
    notice_ok = "P1.6 audit" in notice and "OPEN-BLOCKED" in notice
    remaining = []
    if not (binary_ok and source_archive_ok and key_ok and scripts_ok and comp_ok and sbom_ok and wrapper_ok):
        remaining.append("Provenance verification has FAILED items; fix before distribution.")
    remaining += [
        "GPL-2.0/third-party redistribution review and legal clearance for the two chdman binaries and chd-v4 wrapper are not complete (no legal clearance).",
        "Complete corresponding source offer/availability must be tied to the actual authorized distribution channel; only local draft material exists.",
        "Online cover/metadata sources (PSX Data Center and xlenore) have no verified redistribution license; optional local sidecar saving is not a redistribution right.",
    ]
    return {
        "phase": "P1.5+P1.6",
        "generatedAt": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
        "complianceStatus": "open-blocked",
        "legalClearance": False,
        "binaries": binaries,
        "binaryHashesVerified": binary_ok,
        "componentsManifestConsistent": comp_ok,
        "sbomConsistent": sbom_ok,
        "sourceArchive": {
            "path": str(archive.relative_to(REPO)).replace("\\", "/"),
            "bytes": archive.stat().st_size if archive.is_file() else 0,
            "sha256": archive_actual, "expectedSha256": archive_expected, "ok": source_archive_ok,
        },
        "sourceArchiveVerified": source_archive_ok,
        "sourceKeyFiles": key_hashes,
        "sourceKeyFilesVerified": key_ok,
        "buildScriptsFlagsVerified": scripts_ok,
        "legacyConverterAudited": wrapper_ok and scripts_ok,
        "legacyConverter": {
            "name": "chd-v4 wrapper (legacy CHD v4 converter)",
            "source": "BuildTools/ChdV4/main.cpp",
            "sourceSha256": wrapper_src_sha,
            "expectedSourceSha256": wrapper_expected,
            "binarySha256": binaries["fontes/tools/chd-v4.exe"]["sha256"],
            "buildScript": "BuildTools/ChdV4/build.ps1",
            "notes": "SPDX BSD-3-Clause wrapper linking GPL-2.0 MAME static libraries; combined binary obligations open-blocked.",
        },
        "historicalLegacyChdmanRemoved": legacy_absent,
        "licenseTexts": licenses,
        "licenseTextsOk": license_texts_ok,
        "sourceOfferMaterialPrepared": source_offer_ok,
        "noticeUpdated": notice_ok,
        "remainingBlockers": remaining,
        "passed": bool(binary_ok and source_archive_ok and key_ok and scripts_ok and comp_ok
                       and sbom_ok and wrapper_ok and legacy_absent and license_texts_ok
                       and source_offer_ok and notice_ok),
    }


def audit_cover_terms() -> dict:
    return {
        "phase": "P1.5+P1.6",
        "auditedAt": "2026-12-20",
        "legalClearance": False,
        "openBlocked": True,
        "psxDataCenter": {
            "url": "https://psxdatacenter.com/",
            "observed": [
                "Public per-serial pages (example https://psxdatacenter.com/psx2/games2/SLUS-20001.html) serve metadata and cover images.",
                "Cover pages credit contributors and state that missing/inaccurate data may be updated; no explicit redistribution license or terms granting redistribution were found in the audited pages.",
                "Application requests per-serial pages/covers on demand, displays attribution and does not bundle or download the whole catalog.",
            ],
            "licenseFound": False,
            "redistributionGranted": False,
            "localSavingNote": "Optional user-requested sidecar save of an already loaded cover beside the verified CHD; personal use only, not a local catalog/cache, not a redistribution grant, respect provider terms.",
        },
        "xlenore": {
            "repositories": ["https://github.com/xlenore/ps2-covers", "https://github.com/xlenore/psx-covers"],
            "observed": [
                "README files document downloading covers for personal DuckStation/PCSX2 setups (PSCoverDL) and credit psxdatacenter.com and other sources.",
                "No explicit LICENSE file was retrievable at raw.githubusercontent.com/<repo>/main/LICENSE during the audit; no explicit redistribution license statement was found in the READMEs.",
                "Application uses only serial fallback URLs on demand with a bounded session memory cache and displays provider attribution.",
            ],
            "licenseFound": False,
            "redistributionGranted": False,
            "localSavingNote": "Optional user-requested sidecar save reuses already loaded bytes; it is not a persistent cache/catalog and does not grant redistribution rights. Respect repository/provider terms.",
        },
        "localSavingNote": "Cover saving is off by default, writes only after verified CHD promotion, uses atomic no-overwrite same-base .jpg/.png sidecars, never performs duplicate downloads and never blocks conversion.",
        "controlsInPlace": [
            "No bundled covers or whole-dataset download", "HTTPS/allowlist host validation",
            "Bounded session memory cache only", "Attribution and provider/source fields",
            "Local sidecar saving is user-requested and does not alter licensing",
        ],
        "remainingBlockers": [
            "No explicit redistribution license verified for PSX Data Center covers or xlenore repositories; public redistribution/legal clarification remains open-blocked.",
        ],
    }


def check_docs() -> dict:
    docs = {
        "install_use": ["README.md", "docs/pt-BR/README.md", "USER-GUIDE.txt", "docs/pt-BR/USER-GUIDE.txt"],
        "compatibility": ["docs/COMPATIBILITY.md", "docs/pt-BR/COMPATIBILITY.md"],
        "third_party": ["THIRD-PARTY.md", "docs/pt-BR/THIRD-PARTY.md"],
    }
    markers = {
        "README.md": ["performance", "custom", "chdman", "cover"],
        "docs/pt-BR/README.md": ["desempenho", "personaliz", "chdman", "capa"],
        "USER-GUIDE.txt": ["performance", "custom", "chdman", "cover"],
        "docs/pt-BR/USER-GUIDE.txt": ["desempenho", "personaliz", "chdman", "capa"],
        "docs/COMPATIBILITY.md": ["custom", "cover"],
        "docs/pt-BR/COMPATIBILITY.md": ["personaliz", "capa"],
        "THIRD-PARTY.md": ["cover", "open", "source"],
        "docs/pt-BR/THIRD-PARTY.md": ["capa", "aberta", "fonte"],
    }
    results = {}
    ok = True
    for rel in [p for group in docs.values() for p in group]:
        path = REPO / rel
        text = path.read_text(encoding="utf-8") if path.is_file() else ""
        missing = [m for m in markers.get(rel, []) if m not in text.lower()]
        item_ok = path.is_file() and not missing
        ok &= item_ok
        results[rel] = {"exists": path.is_file(), "sha256": sha256_file(path) if path.is_file() else "",
                        "missingMarkers": missing, "ok": item_ok}
    comp = json.loads((REPO / "fontes/licenses/COMPONENTS.json").read_text(encoding="utf-8"))
    sbom = json.loads((REPO / "fontes/licenses/SBOM.json").read_text(encoding="utf-8"))
    return {
        "phase": "P1.5+P1.6",
        "generatedAt": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
        "documents": results,
        "complianceStatus": comp.get("complianceStatus"),
        "sbomHasOnlineSources": any(c.get("bom-ref") == "psx-data-center" for c in sbom.get("components", [])),
        "passed": ok and comp.get("complianceStatus") == "open-blocked",
    }


def check_changelog() -> dict:
    data = json.loads((REPO / "fontes/Assets/changelog.json").read_text(encoding="utf-8"))
    entries = {}
    ok = True
    for language in ("en", "pt-BR"):
        lines = data.get(language, [])
        start = next((i for i, l in enumerate(lines) if l.startswith("2.7.0 DEV")), -1)
        dev = []
        if start >= 0:
            for i in range(start, len(lines)):
                if i > start and (lines[i].startswith("2.7.0 —") or lines[i].startswith("2.7.0 DEV")):
                    break
                dev.append(lines[i])
        bullets = [l for l in dev if l.startswith("• ")]
        entry_ok = (start >= 0 and len(bullets) == 10
                    and any(l.startswith("2.7.0 DEV — ") for l in dev)
                    and any(l.startswith("2.7.0 — ") for l in lines)
                    and not any(l.startswith("P1.") for l in lines))
        ok &= entry_ok
        entries[language] = {"title": lines[start] if start >= 0 else "",
                             "topicCount": len(bullets), "bullets": bullets, "ok": entry_ok}
    return {"phase": "P1.5+P1.6", "generatedAt": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
            "entries": entries, "test": {"passed": ok}, "passed": ok}


def sync_source_bundle(source_bundle: Path) -> None:
    for name in ("COMPONENTS.json", "SBOM.json", "MAME-NOTICE.txt"):
        shutil.copy2(REPO / "fontes/licenses" / name, source_bundle / "licenses" / name)
    notices = source_bundle / "notices"
    notices.mkdir(exist_ok=True)
    shutil.copy2(REPO / "THIRD-PARTY.md", notices / "THIRD-PARTY.en.md")
    shutil.copy2(REPO / "docs/pt-BR/THIRD-PARTY.md", notices / "THIRD-PARTY.pt-BR.md")
    readme = source_bundle / "README.md"
    text = readme.read_text(encoding="utf-8")
    if "SOURCE-OFFER.md" not in text:
        text = text.replace("- `SHA256SUMS.txt`", "- `SOURCE-OFFER.md` — local draft corresponding-source offer material (not legal clearance).\n- `SHA256SUMS.txt`")
        readme.write_text(text, encoding="utf-8")
    lines = []
    for p in sorted(source_bundle.rglob("*")):
        if not p.is_file() or p.name == "SHA256SUMS.txt":
            continue
        lines.append(f"{sha256_file(p)}  {p.relative_to(source_bundle).as_posix()}")
    (source_bundle / "SHA256SUMS.txt").write_text("\n".join(lines) + "\n", encoding="utf-8")


def ui_evidence(app: Path, out_dir: Path) -> dict:
    isolated = out_dir / "isolated-work"
    if isolated.exists():
        shutil.rmtree(isolated)
    (isolated / "p15-data").mkdir(parents=True, exist_ok=True)
    (isolated / "smoke-data").mkdir(parents=True, exist_ok=True)
    (isolated / "cache").mkdir(parents=True, exist_ok=True)
    env15 = os.environ.copy()
    env15["CHDOPT_DATA_ROOT"] = str(isolated / "p15-data")
    env15["CHDOPT_TEST_CACHE"] = str(isolated / "cache")
    env_smoke = os.environ.copy()
    env_smoke["CHDOPT_DATA_ROOT"] = str(isolated / "smoke-data")
    env_smoke["CHDOPT_TEST_CACHE"] = str(isolated / "cache")
    # P15 dedicated isolated UI test.
    p15_report = out_dir / "ui/p15-ui-report.json"
    p15_report.parent.mkdir(parents=True, exist_ok=True)
    rc15 = run_on_isolated_desktop(app, ["--p15-ui-test", str(p15_report), str(isolated / "fixtures")],
                                   cwd=app.parent, env=env15, timeout=180)
    # Current UI smoke report/screenshots under this evidence directory.
    smoke_report = out_dir / "ui/smoke-report.txt"
    rc_smoke = run_on_isolated_desktop(app, ["--ui-smoke", str(smoke_report)],
                                       cwd=app.parent, env=env_smoke, timeout=280)
    smoke_text = smoke_report.read_text(encoding="utf-8", errors="replace") if smoke_report.is_file() else ""
    for p in isolated.glob("smoke-report.txt*"):
        if p.is_file() and p != smoke_report:
            shutil.copy2(p, out_dir / "ui" / p.name)
    p15_data = json.loads(p15_report.read_text(encoding="utf-8")) if p15_report.is_file() else {}
    smoke_ok = rc_smoke == 0 and smoke_text and not smoke_text.startswith("FAILURE:")
    shutil.rmtree(isolated, ignore_errors=True)
    result = {
        "phase": "P1.5+P1.6",
        "p15Ui": {"rc": rc15, "report": str(p15_report.relative_to(REPO)).replace("\\", "/"),
                  "passed": p15_data.get("passed") is True, "data": p15_data},
        "uiSmoke": {"rc": rc_smoke, "report": str(smoke_report.relative_to(REPO)).replace("\\", "/"),
                    "passed": bool(smoke_ok), "screenshots": len(list((out_dir / "ui").glob("smoke-report.txt*.png")))},
    }
    result["passed"] = result["p15Ui"]["passed"] and result["uiSmoke"]["passed"] \
        and result["uiSmoke"]["screenshots"] >= 20
    return result


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--app", default=str(REPO / "versions/DEV.staging/application/DiscForge-CHD.exe"))
    parser.add_argument("--out", default=str(REPO / "versions/DEV/p15-p16"))
    parser.add_argument("--skip-ui", action="store_true")
    parser.add_argument("--skip-real", action="store_true")
    args = parser.parse_args()
    app = Path(args.app).resolve()
    out = Path(args.out).resolve()
    out.mkdir(parents=True, exist_ok=True)
    if not app.is_file():
        print(f"missing staged app: {app}", file=sys.stderr)
        return 2
    source_bundle = REPO / "versions/DEV/redistribution/source-bundle"
    sync_source_bundle(source_bundle)
    mame = audit_mame(source_bundle)
    write_json(out / "mame-license-audit.json", mame)
    terms = audit_cover_terms()
    write_json(out / "cover-source-terms.json", terms)
    docs = check_docs()
    write_json(out / "docs-check.json", docs)
    changelog = check_changelog()
    write_json(out / "changelog-check.json", changelog)
    if not (mame.get("passed") and docs.get("passed") and changelog.get("passed")):
        print("P15_EVIDENCE_FAILED compliance/docs/changelog", file=sys.stderr)
        return 1

    ui = {"skipped": True}
    if not args.skip_ui:
        ui = ui_evidence(app, out)
        write_json(out / "ui-evidence.json", ui)
        if not ui.get("passed"):
            print("P15_EVIDENCE_FAILED UI", file=sys.stderr)
            return 1

    real = {"skipped": True}
    if not args.skip_real:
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
            print("P15_EVIDENCE_FAILED real conversion", file=sys.stderr)
            return 1

    gate_generated = {"evidence-manifest.json", "suite-report.json", "suite-output.txt",
                      "dev-gate-report.json", "build-staging.log"}
    files = {}
    for p in sorted(out.rglob("*")):
        if not p.is_file() or p.name in gate_generated:
            continue
        rel = p.relative_to(out).as_posix()
        if rel.startswith("isolated-work/") or rel.endswith(".log"):
            continue
        files[rel] = {"size": p.stat().st_size, "sha256": sha256_file(p)}
    manifest = {
        "phase": "P1.5+P1.6",
        "generatedAt": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
        "sourceFingerprint": p101_common.source_fingerprint(REPO),
        "appSha256": sha256_file(app),
        "appDllSha256": sha256_file(app.parent / "app/DiscForge-CHD.dll"),
        "complianceStatus": "open-blocked",
        "count": len(files),
        "totalBytes": sum(v["size"] for v in files.values()),
        "files": files,
    }
    write_json(out / "evidence-manifest.json", manifest)
    print(json.dumps({"passed": True, "out": str(out), "files": manifest["count"],
                      "bytes": manifest["totalBytes"], "mamePassed": mame["passed"],
                      "docsPassed": docs["passed"], "uiPassed": ui.get("passed"),
                      "realPassed": real.get("passed")}, indent=2))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
