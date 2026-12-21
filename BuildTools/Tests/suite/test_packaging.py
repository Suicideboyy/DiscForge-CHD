"""P0.5 packaging, provenance, source bundle, SBOM, syntax and CI static tests."""
from __future__ import annotations

import json
import py_compile
import re
import subprocess
import sys
from pathlib import Path
from suite import common


@common.test("p05_packaging_components_manifest", "packaging", "COMPONENTS.json valid, hashes match repo binaries and objective compliance is cleared", 30)
def components_manifest(ctx):
    p = ctx.repo / "fontes/licenses/COMPONENTS.json"
    data = json.loads(p.read_text(encoding="utf-8"))
    if data.get("complianceStatus") != "cleared":
        raise AssertionError(f"complianceStatus={data.get('complianceStatus')}")
    notice = data.get("complianceNotice", "").lower()
    if not all(term in notice for term in ("verified", "corresponding source", "license")):
        raise AssertionError("compliance notice missing objective verification wording")
    if "open-blocked" in notice:
        raise AssertionError("compliance notice still contains open-blocked")
    by_id = {c["id"]: c for c in data.get("components", [])}
    for cid in ("mame-chdman-amd-zen3", "mame-chdman-x64", "chd-v4-wrapper"):
        if cid not in by_id:
            raise AssertionError(f"missing component {cid}")
        c = by_id[cid]
        f = ctx.repo / c["file"]
        if not f.is_file():
            raise AssertionError(f"component file missing: {c['file']}")
        if common.sha256(f) != c.get("sha256") or f.stat().st_size != c.get("bytes"):
            raise AssertionError(f"hash/size mismatch {cid}")
        if c.get("sourceCommit") != common.MAME_COMMIT:
            raise AssertionError(f"commit mismatch {cid}")
        if c.get("patches") != []:
            raise AssertionError(f"unexpected undocumented patch list {cid}")
    w = by_id["chd-v4-wrapper"]
    if w.get("sourceSha256") != common.WRAPPER_SOURCE_SHA:
        raise AssertionError("wrapper source hash stale")
    if not w.get("candidateAmdZen3", {}).get("benchmarkDecision"):
        raise AssertionError("AMD candidate benchmark decision absent")
    if w.get("historicalWrapper", {}).get("sha256") != common.HISTORICAL_V4_SHA:
        raise AssertionError("historical wrapper hash missing")
    verify = subprocess.run(
        [sys.executable, "-B", str(ctx.repo / "BuildTools/Tests/verify_compliance.py"), "repo",
         "--repo-root", str(ctx.repo)], capture_output=True, text=True, encoding="utf-8",
        errors="replace", timeout=25)
    if verify.returncode != 0:
        raise AssertionError(f"objective compliance verifier failed: {verify.stderr[-500:]}")
    return "3 CHD components pinned; objective compliance verified/cleared"


@common.test("p05_packaging_sbom_valid_and_consistent", "packaging", "CycloneDX SBOM valid JSON with matching CHD component hashes", 30)
def sbom(ctx):
    p = ctx.repo / "fontes/licenses/SBOM.json"
    data = json.loads(p.read_text(encoding="utf-8"))
    if data.get("bomFormat") != "CycloneDX" or data.get("specVersion") != "1.5":
        raise AssertionError("not CycloneDX 1.5")
    props = {pr["name"]: pr["value"] for pr in data.get("metadata", {}).get("properties", [])}
    if props.get("discforge:complianceStatus") != "cleared":
        raise AssertionError("SBOM compliance status not cleared")
    by_name = {c.get("name", "").lower(): c for c in data.get("components", [])}
    expected = [
        "MAME chdman AMD Zen 3",
        "MAME chdman generic x64",
        "DiscForge CHD v4 wrapper (generic x64)",
    ]
    for name in expected:
        c = by_name.get(name.lower())
        if not c or not c.get("hashes"):
            raise AssertionError(f"SBOM component missing: {name}")
    checks = [
        ("MAME chdman AMD Zen 3", common.PINNED_BINARIES["chdman-amd-zen3.exe"]),
        ("MAME chdman generic x64", common.PINNED_BINARIES["chdman-x64.exe"]),
        ("DiscForge CHD v4 wrapper (generic x64)", common.PINNED_BINARIES["chd-v4.exe"]),
    ]
    for name, h in checks:
        c = by_name[name.lower()]
        if not any(x.get("alg") == "SHA-256" and x.get("content") == h for x in c.get("hashes", [])):
            raise AssertionError(f"SBOM hash mismatch {name}")
    refs = {c.get("bom-ref") for c in data.get("components", [])}
    for dep in data.get("dependencies", []):
        if dep.get("ref") not in refs:
            raise AssertionError(f"dependency ref missing in components: {dep.get('ref')}")
        for child in dep.get("dependsOn", []):
            if child not in refs:
                raise AssertionError(f"dependsOn ref missing in components: {child}")
    return f"CycloneDX components={len(data['components'])}"


@common.test("p05_packaging_docs_and_licenses_updated", "packaging", "Provenance docs, notices and legal texts updated for generic wrapper and objectively verified", 30)
def docs(ctx):
    checks = ["THIRD-PARTY.md", "docs/pt-BR/THIRD-PARTY.md", "fontes/licenses/MAME-NOTICE.txt",
              "BuildTools/ChdV4/README.md", "BuildTools/ChdMan/README.md",
              "fontes/licenses/COMPONENTS.json", "fontes/licenses/SBOM.json"]
    for rel in checks:
        if not (ctx.repo / rel).is_file():
            raise AssertionError(f"missing {rel}")
    for rel in ["THIRD-PARTY.md", "docs/pt-BR/THIRD-PARTY.md", "fontes/licenses/MAME-NOTICE.txt"]:
        text = (ctx.repo / rel).read_text(encoding="utf-8")
        low = text.lower()
        if common.PINNED_BINARIES["chd-v4.exe"] not in text:
            raise AssertionError(f"{rel} lacks generic wrapper hash")
        if "babdfe4c79c631064c0fa7c25fec135add75ad85" not in text:
            raise AssertionError(f"{rel} lacks MAME commit")
        if "open-blocked" in low:
            raise AssertionError(f"{rel} still contains open-blocked")
        if "corresponding-source" not in text:
            raise AssertionError(f"{rel} lacks corresponding-source reference")
        if not any(term in low for term in ("verified", "verificada", "compliance", "conformidade")):
            raise AssertionError(f"{rel} lacks verified compliance wording")
        if "a5da980" not in (ctx.repo / rel).read_text(encoding="utf-8") and rel.endswith("MAME-NOTICE.txt"):
            raise AssertionError("MAME-NOTICE lacks historical a5da980 reference")
    for lic in ["MAME-GPL-2.0.txt", "MAME-LGPL-2.1.txt", "MAME-BSD-3-Clause.txt",
                "MAME-MIT.txt", "MAME-Zlib.txt", "MAME-COPYING-babdfe4.txt",
                "MAME-COPYING-a5da980.txt", "MAME-NOTICE.txt", "COMPONENTS.json", "SBOM.json"]:
        p = ctx.repo / "fontes/licenses" / lic
        if not p.is_file() or p.stat().st_size == 0:
            raise AssertionError(f"missing/empty license {lic}")
    return "docs/licensing objectively verified; texts present"


@common.test("p05_packaging_local_redistribution_source_bundle", "packaging", "Local future-distribution source bundle includes wrapper, MAME archive, licenses, checksums", 60)
def source_bundle(ctx):
    bundle = ctx.repo / "versions/DEV/redistribution/source-bundle"
    if not bundle.is_dir():
        raise common.TestBlocked("local redistribution source bundle not present")
    required = ["README.md", "SHA256SUMS.txt", "wrapper/main.cpp", "wrapper/build.ps1",
                "wrapper/benchmark_wrapper.py", "chdman/build.ps1", "chdman/build-chdman.sh",
                "chdman/README.md", "sources/MAME-babdfe4c79c631064c0fa7c25fec135add75ad85.tar.gz",
                "sources/SHA256.txt", "licenses/MAME-NOTICE.txt", "licenses/COMPONENTS.json",
                "licenses/SBOM.json", "licenses/MAME-GPL-2.0.txt"]
    for rel in required:
        p = bundle / rel
        if not p.is_file() or p.stat().st_size == 0:
            raise AssertionError(f"bundle missing {rel}")
    if common.sha256(bundle / "wrapper/main.cpp") != common.WRAPPER_SOURCE_SHA:
        raise AssertionError("bundle wrapper source hash mismatch")
    if common.sha256(bundle / "sources/MAME-babdfe4c79c631064c0fa7c25fec135add75ad85.tar.gz") != common.MAME_ARCHIVE_SHA:
        raise AssertionError("bundle MAME archive hash mismatch")
    sums = {}
    for line in (bundle / "SHA256SUMS.txt").read_text(encoding="utf-8").splitlines():
        if line.strip():
            h, rel = line.split(None, 1)
            sums[rel.strip()] = h
    for p in bundle.rglob("*"):
        if p.is_file() and p.name != "SHA256SUMS.txt":
            rel = p.relative_to(bundle).as_posix()
            if sums.get(rel) != common.sha256(p):
                raise AssertionError(f"bundle checksum mismatch {rel}")
    return f"bundle files={len(sums)} archive_sha_ok"


@common.test("p05_packaging_staged_application_components_and_licenses", "packaging", "Staged application includes all CHD components, SBOM, manifest and no old wrapper", 30)
def staged_package(ctx):
    app_root = ctx.app_root
    licenses = app_root / "licenses"
    for rel in ["licenses/COMPONENTS.json", "licenses/SBOM.json", "licenses/MAME-NOTICE.txt",
                "licenses/MAME-COPYING-babdfe4.txt", "licenses/MAME-GPL-2.0.txt",
                "documentation/THIRD-PARTY.md", "documentation/pt-BR/THIRD-PARTY.md"]:
        p = app_root / rel
        if not p.is_file() or p.stat().st_size == 0:
            raise AssertionError(f"staged app missing {rel}")
    comp = json.loads((licenses / "COMPONENTS.json").read_text(encoding="utf-8"))
    if comp.get("complianceStatus") != "cleared":
        raise AssertionError("staged manifest compliance status not cleared")
    for src in (ctx.repo / "fontes/licenses").iterdir():
        if src.is_file():
            dest = licenses / src.name
            if not dest.is_file() or common.sha256(dest) != common.sha256(src):
                raise AssertionError(f"staged license missing/mismatched: {src.name}")
    sbom = json.loads((licenses / "SBOM.json").read_text(encoding="utf-8"))
    if sbom.get("bomFormat") != "CycloneDX":
        raise AssertionError("staged SBOM invalid")
    # Embedded resource set from self-test must match pinned current set.
    report = json.loads(ctx.selection_report.read_text(encoding="utf-8"))
    resources = report["actual"].get("embedded_resources", [])
    if not all(r in resources for r in common.PINNED_BINARIES):
        raise AssertionError(f"staged embedded resources incomplete: {resources}")
    return f"staged app root={app_root} licenses/manifest/SBOM present"


@common.test("p05_packaging_ci_workflows_static_validation", "packaging", "CI workflow YAML exists with minimal permissions, pinned actions, no publish steps", 30)
def ci_validation(ctx):
    workflows = sorted((ctx.repo / ".github/workflows").glob("*.yml")) + sorted((ctx.repo / ".github/workflows").glob("*.yaml"))
    if not workflows:
        raise AssertionError("no GitHub Actions workflow files found")
    for wf in workflows:
        text = wf.read_text(encoding="utf-8")
        if "on:" not in text and "on :" not in text:
            raise AssertionError(f"{wf.name}: no trigger")
        # Minimal permissions: no write permissions anywhere.
        if re.search(r"permissions:\s*(write|\{|[\s\S]{0,200}write)", text):
            raise AssertionError(f"{wf.name}: write permission found")
        if "contents: read" not in text:
            raise AssertionError(f"{wf.name}: explicit contents: read missing")
        for line in text.splitlines():
            m = re.match(r"\s*uses:\s*(\S+)", line)
            if m:
                ref = m.group(1).strip("'\"")
                if "@" not in ref:
                    raise AssertionError(f"{wf.name}: unpinned action {ref}")
                _, rev = ref.rsplit("@", 1)
                if not re.fullmatch(r"[0-9a-f]{40}", rev):
                    raise AssertionError(f"{wf.name}: action not pinned to commit SHA: {ref}")
        if re.search(r"(?i)(git\s+push|gh\s+release|upload-release|publish\.ps1|nuget\s+push)", text):
            raise AssertionError(f"{wf.name}: publishing/push command present")
    return f"workflows={[w.name for w in workflows]} permissions=read actions=pinned"


@common.test("p05_packaging_quality_gates_documented", "packaging", "EN/PT-BR quality gates document mandatory release approval criteria", 30)
def quality_gates(ctx):
    for rel in ["docs/QUALITY-GATES.md", "docs/pt-BR/QUALITY-GATES.md"]:
        p = ctx.repo / rel
        if not p.is_file():
            raise AssertionError(f"missing {rel}")
        text = p.read_text(encoding="utf-8").lower()
        groups = [
            ["zero"], ["warning", "warnings", "aviso", "avisos"],
            ["critical", "crítico", "críticos"], ["p0"], ["p1"],
            ["integrity", "integridade"], ["provenance", "procedência"],
            ["license", "licença", "licenças"], ["distribution", "distribuição"],
        ]
        for group in groups:
            if not any(term in text for term in group):
                raise AssertionError(f"{rel} missing gate term group {group}")
    return "EN/PT-BR quality gates present with required criteria"


@common.test("p05_unit_python_source_syntax", "unit", "All repository Python scripts compile cleanly", 60)
def python_syntax(ctx):
    files = []
    for base in (ctx.repo / "BuildTools", ctx.repo / ".specify/scripts/python"):
        if base.is_dir():
            files += [p for p in base.rglob("*.py") if "obj" not in p.parts and "bin" not in p.parts]
    checked = 0
    for p in files:
        try:
            py_compile.compile(str(p), doraise=True, cfile=str(Path(ctx.test_dir("p05_py_syntax")) / (p.stem + ".pyc")))
        except Exception as exc:
            raise AssertionError(f"Python syntax error {p}: {exc}")
        checked += 1
    return f"compiled {checked} Python files"


@common.test("p05_unit_powershell_source_syntax", "unit", "All repository PowerShell scripts parse cleanly", 90)
def powershell_syntax(ctx):
    files = []
    for p in ctx.repo.rglob("*.ps1"):
        if any(part in p.parts for part in ("versions", "obj", "bin", ".vs")):
            continue
        files.append(p)
    if not files:
        raise AssertionError("no PowerShell files found")
    work = ctx.test_dir("p05_ps_syntax")
    manifest = work / "files.txt"
    manifest.write_text("\n".join(str(p) for p in files), encoding="utf-8")
    validator = work / "validate.ps1"
    validator.write_text(
        "$ErrorActionPreference='Stop'\n"
        "$result=@()\n"
        "foreach ($f in Get-Content -LiteralPath '" + str(manifest) + "' -Encoding UTF8) {\n"
        "  $tokens=$null; $errors=$null\n"
        "  [System.Management.Automation.Language.Parser]::ParseFile($f,[ref]$tokens,[ref]$errors) | Out-Null\n"
        "  foreach ($e in $errors) { $result += ($f + ': ' + $e.Message) }\n"
        "}\n"
        "if ($result.Count -gt 0) { $result | ForEach-Object { Write-Output $_ }; exit 1 }\n"
        "Write-Output ('OK ' + (Get-Content -LiteralPath '" + str(manifest) + "' -Encoding UTF8).Count)\n",
        encoding="utf-8")
    cp = subprocess.run(["powershell.exe", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", str(validator)],
                        capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=80)
    if cp.returncode != 0:
        raise AssertionError(f"PowerShell syntax errors: {(cp.stdout + cp.stderr)[-1200:]}")
    return (cp.stdout or "").strip()
