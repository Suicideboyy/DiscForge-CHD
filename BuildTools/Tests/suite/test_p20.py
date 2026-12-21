"""P2.0 release, documentation and GitHub Pages tests."""
from __future__ import annotations

import json
import os
import re
import shutil
import struct
import subprocess
import tempfile
import urllib.parse
from pathlib import Path

from suite import common

REPO = Path(__file__).resolve().parents[3]
RELEASE_ASSETS = {
    "DiscForge-CHD-2.8.0-win-x64.zip",
    "SHA256.txt",
    "DiscForge-CHD-2.8.0-manifest.txt",
    "DiscForge-CHD-2.8.0-source.zip",
    "DiscForge-CHD-2.8.0-corresponding-source.zip",
}


def _png_dims(path: Path) -> tuple[int, int]:
    data = path.read_bytes()[:32]
    if data[:8] != b"\x89PNG\r\n\x1a\n":
        raise AssertionError(f"not a PNG: {path}")
    width, height = struct.unpack(">II", data[16:24])
    return width, height


def _self_report(ctx, exe: Path, work: Path) -> dict:
    out = work / "version.json"
    env = ctx.env({"CHDOPT_DATA_ROOT": str(work / "data"), "CHDOPT_TEST_CACHE": str(work / "cache")})
    cp = subprocess.run([str(exe), "--p18-test", "version_changelog", str(out)],
                        cwd=str(exe.parent), env=env, capture_output=True, text=True,
                        encoding="utf-8", errors="replace", timeout=120)
    if cp.returncode != 0 or not out.is_file():
        raise AssertionError(f"version self-test failed rc={cp.returncode} {cp.stderr[-400:]}")
    return json.loads(out.read_text(encoding="utf-8"))


@common.test("p20_release_stage_version_self", "unit",
             "Stable 2.8.0 vs DEV 2.8.0 stage separation, centralized props, clean packaging scripts, "
             "changelog title and DEV/stable compiled self-tests", 180)
def release_stage(ctx):
    props = (ctx.repo / "Directory.Build.props").read_text(encoding="utf-8")
    csproj = (ctx.repo / "fontes/DiscForge-CHD.csproj").read_text(encoding="utf-8")
    appinfo = (ctx.repo / "fontes/Properties/AppInfo.cs").read_text(encoding="utf-8")
    changelog_app = (ctx.repo / "fontes/Properties/AppChangelog.cs").read_text(encoding="utf-8")
    staging_build = (ctx.repo / "BuildTools/Tests/build_staging.py").read_text(encoding="utf-8")
    stable_build = (ctx.repo / "fontes/build.ps1").read_text(encoding="utf-8")
    publish = (ctx.repo / "Publish.ps1").read_text(encoding="utf-8")
    for marker in ("<DiscForgeVersion>2.8.0</DiscForgeVersion>",
                   "<DiscForgeStage Condition=\"'$(DiscForgeStage)' == ''\">Stable</DiscForgeStage>",
                   "<AssemblyVersion>$(DiscForgeVersion).0</AssemblyVersion>",
                   "<FileVersion>$(DiscForgeVersion).0</FileVersion>",
                   "<InformationalVersion>$(DiscForgeVersion)</InformationalVersion>"):
        if marker not in props:
            raise AssertionError(f"Directory.Build.props missing {marker}")
    if "DISCFORGE_STAGE_DEV" not in csproj or "'$(DiscForgeStage)' == 'DEV'" not in csproj:
        raise AssertionError("csproj stage conditional missing")
    if "DISCFORGE_STAGE_DEV" not in appinfo or 'Stage = "DEV"' not in appinfo or 'Stage = ""' not in appinfo:
        raise AssertionError("AppInfo stage implementation missing")
    if "AppInfo.DisplayName" not in changelog_app or "ApplyStage" not in changelog_app:
        raise AssertionError("AppChangelog does not apply the build stage")
    if "-p:DiscForgeStage=DEV" not in staging_build:
        raise AssertionError("DEV staging build must pass DiscForgeStage=DEV")
    if "-p:DiscForgeStage=Stable" not in stable_build:
        raise AssertionError("stable build must pass DiscForgeStage=Stable")
    if "complianceStatus -ne 'cleared'" not in publish or "corresponding-source.zip" not in publish:
        raise AssertionError("Publish.ps1 must require cleared compliance and include corresponding source")
    if "verify_compliance.py" not in publish:
        raise AssertionError("Publish.ps1 must run objective compliance verification")
    if not (ctx.repo / "BuildTools/Tests/verify_compliance.py").is_file():
        raise AssertionError("objective compliance verifier missing")
    if "Required license material missing" not in stable_build:
        raise AssertionError("packaging must fail when required license material is missing")
    agents_txt = (ctx.repo / "AGENTS.md").read_text(encoding="utf-8")
    for policy_marker in ("Compliance and publication policy", "DEV builds and local validation do not depend on publication gates",
                          "Components previously verified do not require a new audit",
                          "Publication is blocked only for a concrete non-compliance"):
        if policy_marker.lower() not in agents_txt.lower():
            raise AssertionError(f"AGENTS.md missing permanent compliance policy marker: {policy_marker}")
    raw = json.loads((ctx.repo / "fontes/Assets/changelog.json").read_text(encoding="utf-8"))
    for lang in ("en", "pt-BR"):
        if raw[lang][0] != "DiscForge CHD 2.8.0 — 20/12/2026":
            raise AssertionError(f"raw changelog title mismatch: {lang}={raw[lang][0]}")
    work = ctx.test_dir("p20_stage")
    dev = _self_report(ctx, ctx.app, work / "dev")
    if dev.get("passed") is not True or "visible 2.8.0 DEV" not in dev.get("detail", ""):
        raise AssertionError(f"DEV self-test mismatch: {dev}")
    stable_exe = ctx.repo / "versions/2.8.0/application/DiscForge-CHD.exe"
    stable_detail = "not built in this checkout"
    if stable_exe.is_file():
        stable = _self_report(ctx, stable_exe, work / "stable")
        if stable.get("passed") is not True or "visible 2.8.0," not in stable.get("detail", "") \
                or "2.8.0 DEV" in stable.get("detail", ""):
            raise AssertionError(f"stable self-test mismatch: {stable}")
        stable_detail = stable.get("detail", "")
    return f"central version/stage ok; DEV visible 2.8.0 DEV; stable={stable_detail}"


@common.test("p20_public_docs_release_notes_links", "unit",
             "English public docs, 2.8.0 release notes/10-topic changelog, real screenshots and valid "
             "relative/release links with no internal DEV label in public docs", 90)
def public_docs(ctx):
    docs = [
        "README.md", "USER-GUIDE.txt", "CHANGELOG.txt", "RELEASE.md",
        "SOURCE.md", "PUBLISHING.md", "THIRD-PARTY.md", "docs/COMPATIBILITY.md",
        "docs/QUALITY-GATES.md", "TESTS.txt", "CONTRIBUTING.md", "fontes/README.md",
        "docs/pt-BR/README.md", "docs/pt-BR/USER-GUIDE.txt", "docs/pt-BR/COMPATIBILITY.md",
        "docs/pt-BR/THIRD-PARTY.md", "docs/pt-BR/PUBLISHING.md", "docs/pt-BR/RELEASE.md",
        "docs/pt-BR/SOURCE.md", "docs/pt-BR/QUALITY-GATES.md",
    ]
    for rel in docs:
        p = ctx.repo / rel
        if not p.is_file() or p.stat().st_size < 100:
            raise AssertionError(f"missing/empty documentation: {rel}")
    readme = (ctx.repo / "README.md").read_text(encoding="utf-8")
    for marker in ("docs/assets/discforge-logo.png", "docs/assets/screenshots/conversion.png",
                   "## Download", "## Quick start", "## Conversion profiles", "## Compatibility",
                   "## System requirements", "## Build from source", "## Licenses and contributing",
                   "Current version: **2.8.0**", "| `master` | **2.8.0**",
                   "DiscForge-CHD-2.8.0-win-x64.zip", "DiscForge-CHD-2.8.0-corresponding-source.zip"):
        if marker not in readme:
            raise AssertionError(f"README missing {marker}")
    for rel in ("README.md", "USER-GUIDE.txt", "CHANGELOG.txt", "RELEASE.md",
                "docs/COMPATIBILITY.md", "THIRD-PARTY.md"):
        text = (ctx.repo / rel).read_text(encoding="utf-8")
        if "2.8.0 DEV" in text or "2.7.0 DEV" in text:
            raise AssertionError(f"public document contains DEV label: {rel}")
    for rel in ("docs/pt-BR/README.md", "docs/pt-BR/USER-GUIDE.txt", "docs/pt-BR/THIRD-PARTY.md",
                "docs/pt-BR/COMPATIBILITY.md"):
        text = (ctx.repo / rel).read_text(encoding="utf-8")
        if "2.8.0 DEV" in text or "2.7.0 DEV" in text:
            raise AssertionError(f"public PT document contains DEV label: {rel}")
    for rel in ("README.md", "CHANGELOG.txt", "RELEASE.md"):
        low = (ctx.repo / rel).read_text(encoding="utf-8").lower()
        if "redesigned and responsive user interface" not in low \
                or "real-time progress, activity log and system telemetry" not in low:
            raise AssertionError(f"{rel} missing 10-topic release content")
    hl = json.loads((ctx.repo / "fontes/Assets/changelog.json").read_text(encoding="utf-8"))
    for lang in ("en", "pt-BR"):
        lines = hl[lang]
        stable = next(i for i, line in enumerate(lines) if line.startswith("2.7.0 — "))
        if sum(1 for line in lines[:stable] if line.startswith("• ")) != 10:
            raise AssertionError(f"in-app changelog {lang} does not have 10 topics")
    # Relative markdown links and images in public docs.
    link_re = re.compile(r"!?\[[^\]]*\]\(([^)\s]+)(?:\s+\"[^\"]*\")?\)")
    for rel in ("README.md", "SOURCE.md", "PUBLISHING.md", "THIRD-PARTY.md", "RELEASE.md",
                "CONTRIBUTING.md", "docs/pt-BR/README.md", "docs/pt-BR/THIRD-PARTY.md",
                "docs/pt-BR/PUBLISHING.md", "docs/pt-BR/SOURCE.md"):
        path = ctx.repo / rel
        text = path.read_text(encoding="utf-8")
        for m in link_re.finditer(text):
            target = m.group(1).strip("<>")
            if re.match(r"^(https?://|mailto:|#)", target):
                if "releases/download/v2.7.0/" in target:
                    raise AssertionError(f"outdated release link in {rel}: {target}")
                run = re.search(r"/releases/download/v2\.8\.0/([^)#?]+)", target)
                if run and run.group(1) not in RELEASE_ASSETS:
                    raise AssertionError(f"unknown release asset link in {rel}: {target}")
                continue
            local = target.split("#", 1)[0]
            if local and not (path.parent / urllib.parse.unquote(local)).resolve().exists():
                raise AssertionError(f"broken relative link in {rel}: {target}")
    for shot in ("conversion.png", "settings.png", "about.png"):
        p = ctx.repo / "docs/assets/screenshots" / shot
        if not p.is_file() or p.stat().st_size < 5000:
            raise AssertionError(f"missing 2.8.0 screenshot {shot}")
        width, height = _png_dims(p)
        if width < 900 or height < 500:
            raise AssertionError(f"screenshot too small: {shot} {width}x{height}")
    logo = ctx.repo / "docs/assets/discforge-logo.png"
    if not logo.is_file() or _png_dims(logo)[0] < 64:
        raise AssertionError("logo asset missing/invalid")
    return f"docs={len(docs)} validated; screenshots=3; release assets={len(RELEASE_ASSETS)}"


@common.test("p20_github_pages_static_accessibility", "unit",
             "Static dependency-free GitHub Pages (Home/Features/Download/Documentation/Changelog/About), "
             "dark violet responsive accessible markup, valid local links and no placeholders", 90)
def pages_site(ctx):
    pages = {
        "index.html": ("PlayStation", "Download version 2.8.0", "screenshots/conversion.png"),
        "features.html": ("Conversion profiles", "CHDman", "Activity log"),
        "download.html": ("DiscForge CHD 2.8.0", "System requirements", "DiscForge-CHD-2.8.0-win-x64.zip"),
        "documentation.html": ("Installation", "Settings", "Compatibility"),
        "changelog.html": ("2.8.0", "Redesigned and responsive user interface.", "2.7.0"),
        "about.html": ("About DiscForge CHD", "Licenses", "Corresponding source"),
    }
    css = (ctx.repo / "docs/assets/site.css").read_text(encoding="utf-8")
    for token in ("color-scheme: dark", "--accent: #a78bfa", "--bg: #0b0913",
                  ":focus-visible", "prefers-reduced-motion", "@media (max-width: 640px)",
                  ".skip-link", "grid-template-columns"):
        if token not in css:
            raise AssertionError(f"pages CSS missing {token}")
    if "@import" in css or "url(http" in css:
        raise AssertionError("pages CSS must not load external frameworks/fonts")
    if not (ctx.repo / "docs/.nojekyll").is_file():
        raise AssertionError("docs/.nojekyll missing")
    for page, markers in pages.items():
        path = ctx.repo / "docs" / page
        if not path.is_file():
            raise AssertionError(f"missing pages file {page}")
        text = path.read_text(encoding="utf-8")
        for marker in markers:
            if marker not in text:
                raise AssertionError(f"{page} missing {marker}")
        if '<html lang="en">' not in text or 'name="viewport"' not in text \
                or 'name="description"' not in text or '<main id="main"' not in text \
                or 'class="skip-link"' not in text or 'aria-current="page"' not in text:
            raise AssertionError(f"{page} missing accessible/base markup")
        if len(re.findall(r"<h1\b", text)) != 1:
            raise AssertionError(f"{page} must have exactly one h1")
        if "<script" in text.lower() or re.search(r"<link[^>]+href=\"https?://", text):
            raise AssertionError(f"{page} must not load external scripts/styles")
        for bad in ("__PACKAGE_", "lorem ipsum", "TODO", "coming soon", "placeholder"):
            if bad.lower() in text.lower():
                raise AssertionError(f"{page} contains placeholder text: {bad}")
        if "2.7.0" in text and page not in ("changelog.html", "about.html", "documentation.html"):
            raise AssertionError(f"{page} references old version 2.7.0")
        for attr in re.findall(r'(?:href|src)="([^"]+)"', text):
            if re.match(r"^(https?://|mailto:|#)", attr):
                if "/releases/download/v2.7.0/" in attr:
                    raise AssertionError(f"outdated release link in {page}")
                run = re.search(r"/releases/download/v2\.8\.0/([^)#?]+)", attr)
                if run and run.group(1) not in RELEASE_ASSETS:
                    raise AssertionError(f"unknown release asset in {page}: {attr}")
                blob = re.search(r"/blob/master/([^#?]+)", attr)
                if blob and not (ctx.repo / blob.group(1)).exists():
                    raise AssertionError(f"broken GitHub blob link in {page}: {attr}")
                continue
            local = attr.split("#", 1)[0].split("?", 1)[0]
            if local and not (path.parent / local).resolve().exists():
                raise AssertionError(f"broken local asset/link in {page}: {attr}")
    download = (ctx.repo / "docs/download.html").read_text(encoding="utf-8")
    match = re.search(r'id="package-sha256">([0-9a-f]{64})<', download)
    if not match:
        raise AssertionError("download page missing final 64-hex SHA-256")
    manifest = ctx.repo / "versions/2.8.0/DiscForge-CHD-2.8.0-win-x64.zip"
    if manifest.is_file():
        if common.sha256(manifest) != match.group(1):
            raise AssertionError("download page SHA-256 does not match stable package")
    return f"pages={len(pages)} validated; CSS dark violet responsive; screenshots local; SHA-256 present"


@common.test("p20_spec_cleanup_privacy_gitignore", "unit",
             "P2.0 Spec Kit artifacts/context/convergence, consolidated specs index, cleanup evidence, "
             ".gitignore coverage and no private paths/credentials/game/user data in intended Git files", 90)
def spec_privacy(ctx):
    spec = ctx.repo / "specs/013-p20-release-docs-pages"
    for name in ("spec.md", "plan.md", "research.md", "data-model.md", "tasks.md", "analysis.md",
                 "convergence.md", "quickstart.md", "checklists/requirements.md",
                 "review-round1.md", "review-round2.md", "context.txt"):
        if not (spec / name).is_file():
            raise AssertionError(f"missing P2.0 spec artifact {name}")
    text = (spec / "context.txt").read_text(encoding="utf-8").strip()
    if not (0 < len(text) <= 500):
        raise AssertionError(f"P2.0 context length invalid: {len(text)}")
    conv = (spec / "convergence.md").read_text(encoding="utf-8")
    if not all(token in conv for token in ("P0=0", "P1=0", "P2=0", "P3=0", "CONVERGED")):
        raise AssertionError("P2.0 convergence not recorded")
    index = (ctx.repo / "specs/README.md").read_text(encoding="utf-8")
    for number in range(1, 14):
        if f"[{number:03d}]" not in index:
            raise AssertionError(f"specs/README.md missing spec {number:03d}")
    gitignore = (ctx.repo / ".gitignore").read_text(encoding="utf-8")
    for pattern in ("versions/", "**/bin/", "**/obj/", "__pycache__/", "*.log", ".env", "*.tmp"):
        if pattern not in gitignore:
            raise AssertionError(f".gitignore missing {pattern}")
    cleanup = ctx.repo / "versions/DEV/p20/cleanup-report.json"
    if cleanup.is_file():
        cdata = json.loads(cleanup.read_text(encoding="utf-8"))
        if cdata.get("freedBytes", 0) <= 0 or not cdata.get("removed"):
            raise AssertionError("cleanup report empty")
    # Scan intended Git files (tracked + untracked non-ignored copies, including same content on disk)
    # excluding generated build paths and local versions.
    forbidden = [re.compile(p) for p in (
        "E:" + r"\\torrent", "C:" + r"\\Users\\" + "andre",
        "C:" + "/Users/" + "andre", "ghp" + r"_[A-Za-z0-9]{20,}",
        "gho" + r"_[A-Za-z0-9]{20,}", r"-----BEGIN (?:RSA |EC |OPENSSH )?PRIVATE KEY-----",
    )]
    output = subprocess.run(["git", "ls-files"], cwd=str(ctx.repo), capture_output=True, text=True,
                            encoding="utf-8", errors="replace", timeout=60).stdout
    output += subprocess.run(["git", "ls-files", "--others", "--exclude-standard"], cwd=str(ctx.repo),
                             capture_output=True, text=True, encoding="utf-8", errors="replace",
                             timeout=60).stdout
    files = sorted({line.strip() for line in output.splitlines() if line.strip()})
    if not files:
        raise AssertionError("no Git files enumerated")
    for rel in files:
        if rel.startswith("versions/") or "/__pycache__/" in rel or rel.endswith((".log", ".pyc")):
            raise AssertionError(f"local build/DEV file is not ignored: {rel}")
        if rel.lower().endswith((".iso", ".chd", ".cue")) or rel.lower().endswith("/preferences.json"):
            raise AssertionError(f"game/user data file in Git candidates: {rel}")
    skip_ext = {".exe", ".dll", ".png", ".ico", ".7z", ".zip", ".gz", ".tar", ".woff", ".woff2"}
    for rel in files:
        p = ctx.repo / rel
        if not p.is_file() or p.suffix.lower() in skip_ext:
            continue
        try:
            if p.stat().st_size > 2_000_000:
                continue
            content = p.read_text(encoding="utf-8", errors="ignore")
        except OSError:
            continue
        for rx in forbidden:
            if rx.search(content):
                raise AssertionError(f"private/credential pattern {rx.pattern} in {rel}")
    return (f"spec/context={len(text)} chars; specs index 001-013; git candidates={len(files)} "
            f"clean of private paths/credentials/user data")
