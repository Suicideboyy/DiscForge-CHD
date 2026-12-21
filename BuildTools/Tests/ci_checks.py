#!/usr/bin/env python3
"""Local/CI validation helpers: syntax, components/provenance and package checks."""
from __future__ import annotations

import argparse
import hashlib
import json
import os
import py_compile
import re
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

REPO = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
if str(HERE) not in sys.path:
    sys.path.insert(0, str(HERE))
import verify_compliance  # noqa: E402

PINNED = {
    "chdman-amd-zen3.exe": "a0ad59cbd71828af97172c0779a37a15166f80e0a8d5c0bb1b7d33be93786122",
    "chdman-x64.exe": "284a40208b1f46f5b25d963d5119bb051848baa803aa95fc678e9ec5d2b4dc54",
    "chd-v4.exe": "8e11a69929a8e833f632d1959b1aae1d2cfcc1d9c4c181473bfd7f2ede6458b0",
}


def sha(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for c in iter(lambda: f.read(1 << 20), b""):
            h.update(c)
    return h.hexdigest()


def syntax_checks(repo: Path) -> int:
    py_files = [p for p in (repo / "BuildTools").rglob("*.py") if "obj" not in p.parts and "bin" not in p.parts]
    py_files += [p for p in (repo / ".specify/scripts/python").rglob("*.py")] if (repo / ".specify/scripts/python").is_dir() else []
    tmp = Path(tempfile.mkdtemp(prefix="discforge-syntax-"))
    try:
        for p in py_files:
            py_compile.compile(str(p), doraise=True, cfile=str(tmp / (str(abs(hash(str(p)))) + ".pyc")))
    finally:
        shutil.rmtree(tmp, ignore_errors=True)
    ps_files = [p for p in repo.rglob("*.ps1") if not any(x in p.parts for x in ("versions", "obj", "bin", ".vs"))]
    manifest = Path(tempfile.mkdtemp(prefix="discforge-ps-")) / "files.txt"
    try:
        manifest.write_text("\n".join(str(p) for p in ps_files), encoding="utf-8")
        validator = manifest.with_name("validate.ps1")
        validator.write_text(
            "$ErrorActionPreference='Stop'\n$bad=@()\n"
            "foreach ($f in Get-Content -LiteralPath '" + str(manifest) + "' -Encoding UTF8) {\n"
            "  $tokens=$null; $errors=$null\n"
            "  [System.Management.Automation.Language.Parser]::ParseFile($f,[ref]$tokens,[ref]$errors) | Out-Null\n"
            "  foreach ($e in $errors) { $bad += ($f + ': ' + $e.Message) }\n}\n"
            "if ($bad.Count -gt 0) { $bad | ForEach-Object { Write-Output $_ }; exit 1 }\n"
            "Write-Output ('PS_OK ' + (Get-Content -LiteralPath '" + str(manifest) + "' -Encoding UTF8).Count)\n",
            encoding="utf-8")
        cp = subprocess.run(["powershell.exe", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", str(validator)],
                            capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=120)
        if cp.returncode != 0:
            print(cp.stdout + cp.stderr, file=sys.stderr)
            return 1
        print(f"PY_OK {len(py_files)} {(cp.stdout or '').strip()}")
    finally:
        shutil.rmtree(manifest.parent, ignore_errors=True)
    workflows = sorted((repo / ".github/workflows").glob("*.yml")) + sorted((repo / ".github/workflows").glob("*.yaml"))
    for wf in workflows:
        text = wf.read_text(encoding="utf-8")
        if "on:" not in text or "contents: read" not in text:
            print(f"workflow missing trigger/read-only permissions: {wf}", file=sys.stderr)
            return 1
        if re.search(r"permissions:\s*(write|\{|[\s\S]{0,200}write)", text):
            print(f"workflow write permission found: {wf}", file=sys.stderr)
            return 1
        for line in text.splitlines():
            m = re.match(r"\s*uses:\s*(\S+)", line)
            if m:
                ref = m.group(1).strip("'\"")
                if "@" not in ref or not re.fullmatch(r"[0-9a-f]{40}", ref.rsplit("@", 1)[1]):
                    print(f"workflow action not commit-pinned: {wf} {ref}", file=sys.stderr)
                    return 1
        if re.search(r"(?i)(git\s+push|gh\s+release|upload-release|publish\.ps1|nuget\s+push)", text):
            print(f"workflow publishing command found: {wf}", file=sys.stderr)
            return 1
    invalid = [p for p in repo.rglob("*.py") if "versions" in p.parts and "source-bundle" in p.parts]
    print(f"WORKFLOW_OK {len(workflows)} files; syntax checks passed")
    return 0


def component_checks(repo: Path) -> int:
    try:
        summary = verify_compliance.verify_repo(repo)
    except Exception as exc:
        print(f"objective compliance verification failed: {exc}", file=sys.stderr)
        return 1
    comp = json.loads((repo / "fontes/licenses/COMPONENTS.json").read_text(encoding="utf-8"))
    if comp.get("complianceStatus") != "cleared":
        print("COMPONENTS.json compliance status must be cleared", file=sys.stderr)
        return 1
    for c in comp["components"]:
        if c.get("file", "").startswith("fontes/tools/"):
            p = repo / c["file"]
            if not p.is_file() or sha(p) != c["sha256"] or p.stat().st_size != c["bytes"]:
                print(f"component mismatch: {c['id']}", file=sys.stderr)
                return 1
    sbom = json.loads((repo / "fontes/licenses/SBOM.json").read_text(encoding="utf-8"))
    if sbom.get("bomFormat") != "CycloneDX":
        print("SBOM invalid", file=sys.stderr)
        return 1
    for name, h in PINNED.items():
        p = repo / "fontes/tools" / name
        if not p.is_file() or sha(p) != h:
            print(f"bundled binary mismatch: {name}", file=sys.stderr)
            return 1
    if (repo / "fontes/tools/chdman.exe").exists():
        print("old chdman.exe still present", file=sys.stderr)
        return 1
    licenses = list((repo / "fontes/licenses").glob("MAME-*.txt"))
    if len(licenses) < 8:
        print("MAME license texts incomplete", file=sys.stderr)
        return 1
    print(f"COMPONENTS_OK binaries={len(PINNED)} licenses={len(licenses)} "
          f"compliance={summary.get('complianceStatus')}")
    return 0


def package_checks(app: Path) -> int:
    app = app.resolve()
    if not app.is_dir():
        print(f"package dir missing: {app}", file=sys.stderr)
        return 1
    required = ["DiscForge-CHD.exe", "app/DiscForge-CHD.dll", "app/DiscForge.Launcher.dll",
                "app/DiscForge-CHD.runtimeconfig.json", "documentation/THIRD-PARTY.md",
                "documentation/pt-BR/THIRD-PARTY.md", "licenses/COMPONENTS.json", "licenses/SBOM.json",
                "licenses/MAME-NOTICE.txt", "licenses/MAME-GPL-2.0.txt",
                "licenses/MAME-COPYING-babdfe4.txt", "licenses/MAME-COPYING-a5da980.txt"]
    for rel in required:
        if not (app / rel).is_file() or (app / rel).stat().st_size == 0:
            print(f"staged package missing: {rel}", file=sys.stderr)
            return 1
    try:
        verify_compliance.verify_package(app, repo=REPO)
    except Exception as exc:
        print(f"staged package compliance verification failed: {exc}", file=sys.stderr)
        return 1
    # Exercise embedded resource self-test with isolated cache.
    cache = Path(tempfile.mkdtemp(prefix="discforge-ci-cache-"))
    out = cache / "selection.json"
    env = os.environ.copy()
    env["CHDOPT_TEST_CACHE"] = str(cache)
    env["CHDOPT_DATA_ROOT"] = str(cache / "data")
    try:
        cp = subprocess.run([str(app / "DiscForge-CHD.exe"), "--tool-selection-test", str(out)],
                            cwd=str(app), env=env, capture_output=True, text=True, timeout=120)
        if cp.returncode != 0 or not out.is_file():
            print(f"selection self-test failed rc={cp.returncode}", file=sys.stderr)
            return 1
        data = json.loads(out.read_text(encoding="utf-8"))
        resources = data.get("actual", {}).get("embedded_resources", [])
        if data.get("passed") is not True or not all(r in resources for r in PINNED) or "chdman.exe" in resources:
            print(f"staged resources invalid: {resources}", file=sys.stderr)
            return 1
    finally:
        shutil.rmtree(cache, ignore_errors=True)
    files = [p for p in app.rglob("*") if p.is_file()]
    print(f"PACKAGE_OK files={len(files)} bytes={sum(p.stat().st_size for p in files)}")
    return 0


def audit_report(report: Path) -> int:
    if not report.is_file():
        print("audit report missing", file=sys.stderr)
        return 1
    data = json.loads(report.read_text(encoding="utf-8-sig"))
    # dotnet list package --format json exposes vulnerabilities in package entries when present.
    text = json.dumps(data).lower()
    if '"vulnerabilities"' in text and re.search(r'"vulnerabilities"\s*:\s*\[[^\]]+\]', text):
        print("vulnerable NuGet packages reported", file=sys.stderr)
        return 1
    print("AUDIT_OK no vulnerable packages reported")
    return 0


def main() -> int:
    p = argparse.ArgumentParser()
    p.add_argument("mode", choices=["syntax", "components", "package", "audit"])
    p.add_argument("--repo-root", default=str(REPO))
    p.add_argument("--app", default=str(REPO / "versions/DEV.staging/application"))
    p.add_argument("--report", default=None)
    args = p.parse_args()
    repo = Path(args.repo_root).resolve()
    if args.mode == "syntax":
        return syntax_checks(repo)
    if args.mode == "components":
        return component_checks(repo)
    if args.mode == "package":
        return package_checks(Path(args.app))
    if args.mode == "audit":
        return audit_report(Path(args.report) if args.report else repo / "audit.json")
    return 2


if __name__ == "__main__":
    raise SystemExit(main())
