#!/usr/bin/env python3
"""Generate P2.0 release/documentation/GitHub Pages evidence under versions/DEV/p20.

Validates the clean 2.8.0 portable package, corresponding source archive,
fresh isolated install, real 2.8.0 UI screenshots, documentation links, static
GitHub Pages rendering (headless Edge screenshots), compliance materials,
cleanup/privacy checks and release plan. Never commits, pushes or publishes.
Frozen historical P2.0 evidence generator: it records the phase-time compliance
state; current P2.1 compliance is verified by `verify_compliance.py`.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
import time
import urllib.parse
import zipfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[1]
sys.path.insert(0, str(HERE))
import p101_common  # noqa: E402
from suite.isolated_desktop import run_on_isolated_desktop  # noqa: E402
from run_real_conversion_ui import png_stats  # noqa: E402
from validate_p20 import P20_ADDED_CHECKS  # noqa: E402

VERSION = "2.8.0"
RELEASE_ASSETS = {
    f"DiscForge-CHD-{VERSION}-win-x64.zip",
    "SHA256.txt",
    f"DiscForge-CHD-{VERSION}-manifest.txt",
    f"DiscForge-CHD-{VERSION}-source.zip",
    f"DiscForge-CHD-{VERSION}-corresponding-source.zip",
}
REQUIRED_DOCS = [
    "README.md", "USER-GUIDE.txt", "CHANGELOG.txt", "RELEASE.md",
    "SOURCE.md", "PUBLISHING.md", "THIRD-PARTY.md", "docs/COMPATIBILITY.md",
    "docs/QUALITY-GATES.md", "TESTS.txt", "CONTRIBUTING.md", "fontes/README.md",
    "docs/pt-BR/README.md", "docs/pt-BR/USER-GUIDE.txt", "docs/pt-BR/COMPATIBILITY.md",
    "docs/pt-BR/THIRD-PARTY.md", "docs/pt-BR/PUBLISHING.md", "docs/pt-BR/RELEASE.md",
    "docs/pt-BR/SOURCE.md", "docs/pt-BR/QUALITY-GATES.md",
]
PAGES = {
    "index.html": ("PlayStation", "Download version 2.8.0", "screenshots/conversion.png"),
    "features.html": ("Conversion profiles", "CHDman", "Activity log"),
    "download.html": ("DiscForge CHD 2.8.0", "System requirements", f"DiscForge-CHD-{VERSION}-win-x64.zip"),
    "documentation.html": ("Installation", "Settings", "Compatibility"),
    "changelog.html": ("2.8.0", "Redesigned and responsive user interface.", "2.7.0"),
    "about.html": ("About DiscForge CHD", "Licenses", "Corresponding source"),
}


def sha256(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def write_json(path: Path, data) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(data, indent=2, ensure_ascii=False), encoding="utf-8")


def run(cmd: list[str], cwd: Path | None = None, timeout: int = 600,
        env: dict | None = None, capture: bool = True) -> subprocess.CompletedProcess:
    return subprocess.run([str(c) for c in cmd], cwd=str(cwd or REPO), timeout=timeout,
                          capture_output=capture, text=True, encoding="utf-8", errors="replace",
                          env=env)


def stable_selftest(exe: Path) -> dict:
    tmp = Path(tempfile.mkdtemp(prefix="discforge-p20-selftest-"))
    try:
        out = tmp / "version.json"
        env = os.environ.copy()
        env["CHDOPT_DATA_ROOT"] = str(tmp / "data")
        env["CHDOPT_TEST_CACHE"] = str(tmp / "cache")
        cp = run([exe, "--p18-test", "version_changelog", out], cwd=exe.parent, timeout=120, env=env)
        data = json.loads(out.read_text(encoding="utf-8")) if out.is_file() else {}
        data["returncode"] = cp.returncode
        return data
    finally:
        shutil.rmtree(tmp, ignore_errors=True)


def file_version_info(dll: Path) -> dict:
    script = ("$v=(Get-Item -LiteralPath $env:DF_DLL).VersionInfo;"
              "Write-Output ('FileVersion='+$v.FileVersion);"
              "Write-Output ('ProductVersion='+$v.ProductVersion);"
              "Write-Output ('ProductName='+$v.ProductName)")
    env = os.environ.copy()
    env["DF_DLL"] = str(dll)
    cp = subprocess.run(["powershell.exe", "-NoProfile", "-NonInteractive", "-Command", script],
                        capture_output=True, text=True, env=env, timeout=60)
    result = {}
    for line in cp.stdout.splitlines():
        if "=" in line:
            k, v = line.split("=", 1)
            result[k.strip()] = v.strip()
    return result


def make_source_snapshot(output: Path) -> dict:
    """Archive the current intended Git source snapshot (tracked + untracked non-ignored)."""
    raw = subprocess.run(["git", "ls-files", "-z", "--cached", "--others", "--exclude-standard"],
                         cwd=str(REPO), capture_output=True, check=True, timeout=120).stdout
    rels = sorted({part.decode("utf-8") for part in raw.split(b"\0") if part})
    prefix = f"DiscForge-CHD-{VERSION}-source/"
    included = []
    excluded = []
    with zipfile.ZipFile(output, "w", zipfile.ZIP_DEFLATED, compresslevel=6) as zf:
        fixed = (2026, 12, 20, 0, 0, 0)
        for rel in rels:
            p = REPO / rel
            bad = (rel.startswith("versions/") or "/__pycache__/" in rel
                   or rel.endswith((".log", ".pyc", ".tmp", ".user", ".suo"))
                   or rel.lower().endswith(("/preferences.json", "/analysis-index.json", ".iso", ".chd", ".cue")))
            if bad or not p.is_file():
                excluded.append(rel)
                continue
            info = zipfile.ZipInfo(prefix + rel, date_time=fixed)
            info.compress_type = zipfile.ZIP_DEFLATED
            info.external_attr = (0o644 & 0xFFFF) << 16
            with p.open("rb") as src, zf.open(info, "w") as dst:
                shutil.copyfileobj(src, dst, 1 << 20)
            included.append(rel)
    required = {"Directory.Build.props", "Publish.ps1", "README.md", "RELEASE.md", "SOURCE.md",
                "PUBLISHING.md", "USER-GUIDE.txt", "CHANGELOG.txt", "TESTS.txt", "THIRD-PARTY.md",
                "fontes/DiscForge-CHD.csproj", "fontes/Assets/changelog.json",
                "BuildTools/Tests/run_suite.py", "docs/index.html", "specs/README.md"}
    return {
        "path": f"versions/{VERSION}/{output.name}",
        "exists": output.is_file(),
        "bytes": output.stat().st_size,
        "sha256": sha256(output),
        "files": len(included),
        "containsRequired": required <= set(included),
        "excludedIgnored": not any(r.startswith("versions/") for r in included),
        "excluded": excluded,
    }


def update_sha256(folder: Path, names: list[str]) -> None:
    lines = []
    for name in names:
        p = folder / name
        if not p.is_file():
            continue
        lines.append(f"{sha256(p).upper()}  {name}")
    (folder / "SHA256.txt").write_text("\r\n".join(lines) + "\r\n", encoding="utf-8")


def release_checks(app_dev: Path, work: Path) -> dict:
    folder = REPO / "versions" / VERSION
    portable = folder / "application"
    zip_path = folder / f"DiscForge-CHD-{VERSION}-win-x64.zip"
    manifest_path = folder / f"DiscForge-CHD-{VERSION}-manifest.txt"
    sha_path = folder / "SHA256.txt"
    notes_path = folder / "RELEASE.md"
    corr_path = folder / f"DiscForge-CHD-{VERSION}-corresponding-source.zip"
    make_corr = HERE / "make_corresponding_source.py"
    cp = run([sys.executable, "-B", make_corr, "--version", VERSION, "--output", corr_path], timeout=300)
    write_json(work / "corresponding-source-build.json", {
        "returncode": cp.returncode, "stdout": cp.stdout, "stderr": cp.stderr,
    })
    if cp.returncode != 0 or not corr_path.is_file():
        raise RuntimeError(f"corresponding source build failed: {cp.stderr[-500:]}")
    update_download_page({"package": {"sha256": sha256(zip_path),
                                      "bytes": zip_path.stat().st_size}})
    source_path = folder / f"DiscForge-CHD-{VERSION}-source.zip"
    source_info = make_source_snapshot(source_path)
    update_sha256(folder, [zip_path.name, manifest_path.name, corr_path.name, source_path.name])
    # Manifest must match both the extracted portable tree and ZIP entries.
    manifest_entries: dict[str, tuple[str, int]] = {}
    for line in manifest_path.read_text(encoding="utf-8").splitlines():
        if not line.strip():
            continue
        h, size, rel = line.split(None, 2)
        manifest_entries[rel.strip()] = (h.lower(), int(size))
    app_files = {p.relative_to(portable).as_posix(): p for p in portable.rglob("*") if p.is_file()}
    manifest_matches = set(manifest_entries) == set(app_files) and all(
        manifest_entries[rel][0] == sha256(p) and manifest_entries[rel][1] == p.stat().st_size
        for rel, p in app_files.items())
    zip_matches = False
    with zipfile.ZipFile(zip_path) as zf:
        names = {n for n in zf.namelist() if not n.endswith("/")}
        zip_matches = names == set(manifest_entries)
        if zip_matches:
            for rel in names:
                with zf.open(rel) as stream:
                    hh = hashlib.sha256()
                    size = 0
                    for chunk in iter(lambda: stream.read(1 << 20), b""):
                        hh.update(chunk)
                        size += len(chunk)
                    if hh.hexdigest() != manifest_entries[rel][0] or size != manifest_entries[rel][1]:
                        zip_matches = False
                        break
    sha_map = {}
    for line in sha_path.read_text(encoding="utf-8").splitlines():
        if line.strip():
            h, name = line.split(None, 1)
            sha_map[name.strip().lstrip("*")] = h.upper()
    sha_matches = all(name in sha_map and (folder / name).is_file()
                      and sha256(folder / name).upper() == sha_map[name]
                      for name in (zip_path.name, manifest_path.name, corr_path.name,
                                   source_path.name))
    release_text = notes_path.read_text(encoding="utf-8")
    highlight_block = release_text.split("## Highlights", 1)[-1].split("## ", 1)[0]
    topics = [line for line in highlight_block.splitlines() if line.startswith("- ")]
    app_exe = portable / "DiscForge-CHD.exe"
    app_dll = portable / "app/DiscForge-CHD.dll"
    selftest = stable_selftest(app_exe)
    dev_selftest = stable_selftest(app_dev)
    ver = file_version_info(app_dll)
    # Clean content checks.
    allowed_docs = {
        "documentation/CHANGELOG.txt", "documentation/THIRD-PARTY.md", "documentation/COMPATIBILITY.md",
        "documentation/pt-BR/README.md", "documentation/pt-BR/USER-GUIDE.txt",
        "documentation/pt-BR/COMPATIBILITY.md", "documentation/pt-BR/THIRD-PARTY.md",
    }
    rel_names = set(app_files)
    doc_files = {n for n in rel_names if n.startswith("documentation/")}
    docs_exact = doc_files == allowed_docs
    packaged_map = {
        "USER-GUIDE.txt": "USER-GUIDE.txt",
        "documentation/CHANGELOG.txt": "CHANGELOG.txt",
        "documentation/THIRD-PARTY.md": "THIRD-PARTY.md",
        "documentation/COMPATIBILITY.md": "docs/COMPATIBILITY.md",
        "documentation/pt-BR/README.md": "docs/pt-BR/README.md",
        "documentation/pt-BR/USER-GUIDE.txt": "docs/pt-BR/USER-GUIDE.txt",
        "documentation/pt-BR/COMPATIBILITY.md": "docs/pt-BR/COMPATIBILITY.md",
        "documentation/pt-BR/THIRD-PARTY.md": "docs/pt-BR/THIRD-PARTY.md",
    }
    packaged_docs_match = all(
        (portable / rel).is_file() and (REPO / src).is_file()
        and sha256(portable / rel) == sha256(REPO / src)
        for rel, src in packaged_map.items())
    broken_packaged_links = []
    md_link_re = re.compile(r"!?\[[^\]]*\]\(([^)\s]+)(?:\s+\"[^\"]*\")?\)")
    for rel in packaged_map:
        pkg_file = portable / rel
        if not pkg_file.is_file():
            continue
        text = pkg_file.read_text(encoding="utf-8", errors="ignore")
        for m in md_link_re.finditer(text):
            target = m.group(1).strip("<>")
            if re.match(r"^(https?://|mailto:|#)", target):
                continue
            local = urllib.parse.unquote(target.split("#", 1)[0])
            if local and not (pkg_file.parent / local).resolve().exists():
                broken_packaged_links.append(f"{rel}: {target}")
    forbidden_ext = (".cs", ".csproj", ".sln", ".py", ".ps1", ".sh", ".cpp", ".c", ".h", ".hh", ".mdproj")
    text_files = [p for p in app_files.values() if p.suffix.lower() in
                  (".txt", ".md", ".json", ".xml", ".config", ".deps") or p.name == ".nojekyll"]
    private_patterns = [re.compile(p) for p in (
        "C:" + r"\\Users\\" + "andre", "E:" + r"\\torrent",
        "ghp" + r"_[A-Za-z0-9]{20,}", "gho" + r"_[A-Za-z0-9]{20,}",
        r"-----BEGIN (?:RSA |EC |OPENSSH )?PRIVATE KEY-----",
    )]
    text_private = []
    for p in text_files:
        try:
            txt = p.read_text(encoding="utf-8", errors="ignore")
        except OSError:
            continue
        for rx in private_patterns:
            if rx.search(txt):
                text_private.append(p.relative_to(portable).as_posix())
                break
    clean_checks = {
        "noSourceCode": not any(n.lower().endswith(forbidden_ext) for n in rel_names)
        and not any(n.startswith("BuildTools/") or n.startswith("fontes/") for n in rel_names),
        "noTestsOrFixtures": not any(("test" in n.lower() or "fixture" in n.lower()) for n in rel_names),
        "noDevDocs": docs_exact and not any(n in rel_names for n in
                    ("documentation/TESTS.txt", "documentation/QUALITY-GATES.md", "documentation/SOURCE.md",
                     "documentation/PUBLISHING.md", "documentation/RELEASE.md")),
        "noUserData": not any(n.lower().endswith(("preferences.json", "analysis-index.json", ".user", ".suo"))
                              or "customprofile" in n.lower() for n in rel_names),
        "noLogsOrIndex": not any(n.lower().endswith(".log") or "/logs/" in n.lower()
                                 or "analysis-index" in n.lower() for n in rel_names),
        "noStoredCovers": not any(n.lower().endswith((".jpg", ".jpeg", ".webp"))
                                  or ("cover" in n.lower() and n.lower().endswith((".png", ".jpg")))
                                  for n in rel_names),
        "noPrivatePaths": not text_private,
        "noCorrespondingSourceInsideZip": not any("corresponding-source" in n.lower()
                                                  or n.lower().endswith(".tar.gz") for n in rel_names),
        "noOldChdman": not any(n.lower() in ("chdman.exe", "fontes/tools/chdman.exe") for n in rel_names),
    }
    # Corresponding source verification.
    corr_files: list[str] = []
    corr_sums_ok = False
    with zipfile.ZipFile(corr_path) as cz:
        corr_files = [n for n in cz.namelist() if not n.endswith("/")]
        prefix = f"DiscForge-CHD-{VERSION}-corresponding-source/"
        sums_name = next((n for n in corr_files if n.endswith("SHA256SUMS.txt")), "")
        if sums_name:
            sums_text = cz.read(sums_name).decode("utf-8")
            expected_sums = {}
            for line in sums_text.splitlines():
                if line.strip():
                    h, rel = line.split(None, 1)
                    expected_sums[rel.strip()] = h.lower()
            actual_entries = {n[len(prefix):]: n for n in corr_files
                              if n.startswith(prefix) and n != sums_name}
            corr_sums_ok = set(expected_sums) == set(actual_entries)
            if corr_sums_ok:
                for rel, n in actual_entries.items():
                    hh = hashlib.sha256()
                    with cz.open(n) as stream:
                        for chunk in iter(lambda: stream.read(1 << 20), b""):
                            hh.update(chunk)
                    if hh.hexdigest() != expected_sums[rel]:
                        corr_sums_ok = False
                        break
    corr_required = {
        "wrapper/main.cpp", "wrapper/build.ps1", "chdman/build.ps1", "chdman/build-chdman.sh",
        "sources/MAME-babdfe4c79c631064c0fa7c25fec135add75ad85.tar.gz",
        "SOURCE-OFFER.md", "README.md", "licenses/MAME-GPL-2.0.txt",
        "licenses/COMPONENTS.json", "licenses/SBOM.json", "SHA256SUMS.txt",
    }
    corr_rel = {n[len(f"DiscForge-CHD-{VERSION}-corresponding-source/"):] for n in corr_files}
    corresponding = {
        "path": f"versions/{VERSION}/{corr_path.name}",
        "bytes": corr_path.stat().st_size,
        "sha256": sha256(corr_path),
        "files": len(corr_files),
        "containsMameArchive": "sources/MAME-babdfe4c79c631064c0fa7c25fec135add75ad85.tar.gz" in corr_rel,
        "containsWrapperSource": "wrapper/main.cpp" in corr_rel,
        "containsSourceOffer": "SOURCE-OFFER.md" in corr_rel,
        "containsBuildScripts": "chdman/build.ps1" in corr_rel and "wrapper/build.ps1" in corr_rel,
        "requiredFilesPresent": corr_required <= corr_rel,
        "sha256SumsVerified": corr_sums_ok,
        "separateFromPortable": all(not n.startswith("DiscForge-CHD") or "corresponding" not in n.lower()
                                    for n in rel_names),
    }
    result = {
        "phase": "P2.0",
        "generatedAt": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
        "passed": False,
        "version": selftest.get("version", ""),
        "stage": selftest.get("stage", "<missing>"),
        "displayVersion": selftest.get("displayVersion", "<missing>"),
        "assemblyVersion": selftest.get("assemblyVersion", "<missing>"),
        "fileVersion": selftest.get("fileVersion", "<missing>"),
        "productVersion": selftest.get("productVersion", "<missing>"),
        "productName": ver.get("ProductName", ""),
        "changelogTitle": selftest.get("changelogTitle", "<missing>"),
        "devSelfTest": dev_selftest,
        "stableSelfTest": selftest,
        "package": {
            "path": f"versions/{VERSION}/{zip_path.name}",
            "bytes": zip_path.stat().st_size,
            "sha256": sha256(zip_path),
            "files": len(app_files),
            "extractedBytes": sum(p.stat().st_size for p in app_files.values()),
        },
        "manifest": {
            "path": f"versions/{VERSION}/{manifest_path.name}",
            "files": len(manifest_entries),
            "matchesApplication": manifest_matches and zip_matches,
            "sha256": sha256(manifest_path),
        },
        "sha256File": {"path": f"versions/{VERSION}/SHA256.txt", "matches": sha_matches,
                       "entries": sorted(sha_map)},
        "releaseNotes": {"path": f"versions/{VERSION}/RELEASE.md", "topics": len(topics),
                         "bytes": notes_path.stat().st_size, "sha256": sha256(notes_path)},
        "correspondingSource": corresponding,
        "sourceArchive": source_info,
        "packagedDocsMatchRepo": packaged_docs_match,
        "packagedDocsLinksOk": not broken_packaged_links,
        "packagedBrokenLinks": broken_packaged_links,
        "cleanContentChecks": clean_checks,
        "textPrivateMatches": text_private,
        "documentationFiles": sorted(doc_files),
    }
    result["passed"] = (
        len(topics) == 10 and manifest_matches and zip_matches and sha_matches
        and selftest.get("passed") is True and selftest.get("version") == "2.8.0"
        and selftest.get("stage") == "" and selftest.get("displayVersion") == "2.8.0"
        and selftest.get("assemblyVersion") == "2.8.0.0" and selftest.get("fileVersion") == "2.8.0.0"
        and selftest.get("productVersion") == "2.8.0"
        and selftest.get("changelogTitle") == "DiscForge CHD 2.8.0 — 20/12/2026"
        and dev_selftest.get("passed") is True and dev_selftest.get("stage") == "DEV"
        and dev_selftest.get("displayVersion") == "2.8.0 DEV"
        and "visible 2.8.0 DEV" in dev_selftest.get("detail", "")
        and ver.get("FileVersion") == "2.8.0.0" and ver.get("ProductVersion") == "2.8.0"
        and ver.get("ProductName") == "DiscForge CHD"
        and all(clean_checks.values()) and corresponding["separateFromPortable"]
        and corresponding["requiredFilesPresent"] and corresponding["sha256SumsVerified"]
        and corresponding["containsMameArchive"] and corresponding["containsWrapperSource"]
        and corresponding["containsSourceOffer"] and corresponding["containsBuildScripts"]
        and source_info["exists"] and source_info["containsRequired"] and source_info["excludedIgnored"]
        and packaged_docs_match and not broken_packaged_links
    )
    return result


def fresh_install(zip_path: Path, out_file: Path, out_work: Path) -> dict:
    tmp = Path(tempfile.mkdtemp(prefix="discforge-fresh-install-"))
    extracted = tmp / "portable"
    data_root = tmp / "isolated-data"
    cache_root = tmp / "isolated-cache"
    try:
        with zipfile.ZipFile(zip_path) as zf:
            zf.extractall(extracted)
        exe = extracted / "DiscForge-CHD.exe"
        report = tmp / "startup.txt"
        env = os.environ.copy()
        env["CHDOPT_DATA_ROOT"] = str(data_root)
        env["CHDOPT_TEST_CACHE"] = str(cache_root)
        env["DOTNET_ROOT"] = r"C:\nonexistent-dotnet-root"
        env["DOTNET_MULTILEVEL_LOOKUP"] = "0"
        rc = run_on_isolated_desktop(exe, ["--startup-check", str(report)],
                                     cwd=extracted, env=env, timeout=120)
        text = report.read_text(encoding="utf-8", errors="replace") if report.is_file() else ""
        (out_work / "fresh-startup.txt").write_text(text, encoding="utf-8")
        values = {}
        for line in text.splitlines():
            if "=" in line:
                k, v = line.split("=", 1)
                values[k.strip()] = v.strip()
        pref_path = Path(values.get("Preferences", ""))
        data_layout = sorted(p.relative_to(extracted).as_posix() for p in extracted.rglob("*") if p.is_file())
        extracted_bytes = sum((extracted / n).stat().st_size for n in data_layout)
        startup = {
            "returnCode": rc,
            "startupCheck": values.get("StartupCheck") == "OK",
            "maximized": values.get("Maximized") == "True",
            "state": values.get("State", ""),
            "version": values.get("Version", ""),
            "stage": values.get("Stage", ""),
            "profileCount": int(values.get("ProfileCount", "0") or 0),
            "customProfiles": int(values.get("CustomProfiles", "0") or 0),
            "queue": int(values.get("Queue", "0") or 0),
            "running": values.get("Running") == "True",
            "fresh": values.get("Fresh") == "True",
            "inputEmpty": values.get("Input", "") == "",
            "outputEmpty": values.get("Output", "") == "",
            "language": values.get("Language", ""),
            "deleteOriginal": values.get("DeleteOriginal") == "true",
            "autoIdentify": values.get("AutoIdentify") == "true",
            "online": values.get("Online") == "true",
            "loadCovers": values.get("LoadCovers") == "true",
            "saveCover": values.get("SaveCover") == "true",
            "chdmanPreference": values.get("ChdmanPreference", ""),
            "chdmanFile": values.get("ChdmanFile", ""),
            "chdmanVariant": values.get("ChdmanVariant", ""),
            "chdmanReason": values.get("ChdmanReason", ""),
            "mameVersion": values.get("MameVersion", ""),
            "preferencesUnderIsolatedRoot": pref_path.as_posix().lower().startswith(data_root.as_posix().lower() + "/"),
            "noDevDataInherited": "versions" not in pref_path.as_posix().lower()
                                  and not any("preferences.json" == n.split("/")[-1] for n in data_layout),
            "webView2Native": values.get("WebView2") == "Not used (native charts)",
            "window": values.get("Window", ""),
            "workArea": values.get("WorkArea", ""),
        }
        passed = (
            rc == 0 and startup["startupCheck"] and startup["maximized"]
            and startup["state"] == "Maximized" and startup["version"] == "2.8.0"
            and startup["stage"] == "" and startup["profileCount"] == 6
            and startup["customProfiles"] == 0 and startup["queue"] == 0 and startup["running"] is False
            and startup["fresh"] is True and startup["inputEmpty"] is True and startup["outputEmpty"] is True
            and startup["language"] == "en" and startup["deleteOriginal"] is False
            and startup["autoIdentify"] is True and startup["online"] is True
            and startup["loadCovers"] is True and startup["saveCover"] is False
            and startup["chdmanPreference"] == "auto"
            and startup["chdmanFile"] in ("chdman-amd-zen3.exe", "chdman-x64.exe")
            and bool(startup["chdmanVariant"]) and bool(startup["chdmanReason"])
            and bool(startup["mameVersion"]) and startup["preferencesUnderIsolatedRoot"] is True
            and startup["noDevDataInherited"] is True and startup["webView2Native"] is True
        )
        result = {
            "phase": "P2.0",
            "generatedAt": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
            "passed": passed,
            "extractedOutsideRepo": not str(extracted.resolve()).lower().startswith(str(REPO.resolve()).lower()),
            "independentOfDotnetRoot": env["DOTNET_ROOT"].startswith(r"C:\nonexistent"),
            "packageSha256": sha256(zip_path),
            "extractedFiles": len(data_layout),
            "extractedBytes": extracted_bytes,
            "isolatedDataRootInitiallyEmpty": True,
            "startup": startup,
            "startupText": text,
        }
        write_json(out_file, result)
        return result
    finally:
        shutil.rmtree(tmp, ignore_errors=True)


def ui_capture(stable_app: Path, out_dir: Path) -> dict:
    shots = out_dir / "ui" / "shots"
    if shots.exists():
        shutil.rmtree(shots)
    shots.mkdir(parents=True, exist_ok=True)
    work = Path(tempfile.mkdtemp(prefix="discforge-p20-ui-"))
    try:
        data_root = work / "data"
        cache = work / "cache"
        data_root.mkdir()
        cache.mkdir()
        report = work / "capture.json"
        env = os.environ.copy()
        env["CHDOPT_DATA_ROOT"] = str(data_root)
        env["CHDOPT_TEST_CACHE"] = str(cache)
        rc = run_on_isolated_desktop(stable_app, ["--p20-ui-capture", str(report), str(shots)],
                                     cwd=stable_app.parent, env=env, timeout=180)
        data = json.loads(report.read_text(encoding="utf-8")) if report.is_file() else {}
        docs_dir = REPO / "docs/assets/screenshots"
        docs_dir.mkdir(parents=True, exist_ok=True)
        shot_meta = {}
        for name in ("conversion.png", "settings.png", "about.png"):
            src = shots / name
            dst = docs_dir / name
            ok = src.is_file() and src.stat().st_size > 5000
            if ok:
                shutil.copy2(src, dst)
                st = png_stats(src)
                shot_meta[name] = {
                    "sha256": sha256(src),
                    "bytes": src.stat().st_size,
                    "width": st.get("width", 0),
                    "height": st.get("height", 0),
                    "decoded": st.get("decoded", False),
                    "nonBlank": st.get("nonBlank", False),
                    "docsPath": f"docs/assets/screenshots/{name}",
                    "docsSha256": sha256(dst),
                    "docsShaMatches": sha256(dst) == sha256(src),
                }
            else:
                shot_meta[name] = {"ok": False}
        passed = (
            rc == 0 and data.get("passed") is True and data.get("version") == "2.8.0"
            and data.get("stage") == "" and data.get("displayVersion") == "2.8.0"
            and data.get("maximized") is True and data.get("fresh") is True
            and data.get("profileCount") == 6 and data.get("inputEmpty") is True
            and data.get("outputEmpty") is True and len(shot_meta) == 3
            and all(v.get("nonBlank") is True and v.get("width", 0) >= 900 and v.get("height", 0) >= 500
                    and v.get("docsShaMatches") is True for v in shot_meta.values())
        )
        return {
            "phase": "P2.0",
            "generatedAt": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
            "passed": passed,
            "returnCode": rc,
            "version": data.get("version"),
            "stage": data.get("stage"),
            "displayVersion": data.get("displayVersion"),
            "maximized": data.get("maximized"),
            "fresh": data.get("fresh"),
            "profileCount": data.get("profileCount"),
            "inputEmpty": data.get("inputEmpty"),
            "outputEmpty": data.get("outputEmpty"),
            "screenshots": shot_meta,
            "rawReport": data,
        }
    finally:
        shutil.rmtree(work, ignore_errors=True)


def docs_check() -> dict:
    markers = {
        "README.md": ("2.8.0", "docs/assets/discforge-logo.png", "Download", "Quick start", "Conversion profiles",
                      "Compatibility", "System requirements", "Build from source", "Licenses and contributing"),
        "USER-GUIDE.txt": ("2.8.0", "200%", "multi-column", "indeterminate", "auto-scroll", "segoe fluent icons"),
        "CHANGELOG.txt": ("2.8.0", "Redesigned and responsive user interface", "2.7.0"),
        "RELEASE.md": ("2.8.0", "Redesigned and responsive user interface", "Corresponding source"),
        "SOURCE.md": ("2.8.0", "DiscForgeStage", "GitHub Pages"),
        "PUBLISHING.md": ("2.8.0", "complianceStatus", "corresponding-source"),
        "THIRD-PARTY.md": ("2.8.0", "open-blocked", "xlenore", "corresponding-source"),
        "CONTRIBUTING.md": ("dev", "SharpCompress", "isolated desktop"),
        "docs/COMPATIBILITY.md": ("2.8.0", "custom", "cover"),
        "docs/QUALITY-GATES.md": ("P2.0", "G8", "open-blocked"),
        "TESTS.txt": ("P2.0", "2.8.0", "245"),
        "fontes/README.md": ("2.8.0", "DiscForgeStage", "p20"),
        "docs/pt-BR/README.md": ("2.8.0", "200%", "múltiplas colunas", "rolagem automática", "indeterminado"),
        "docs/pt-BR/USER-GUIDE.txt": ("2.8.0", "200%", "múltiplas colunas"),
        "docs/pt-BR/THIRD-PARTY.md": ("2.8.0", "xlenore", "open-blocked"),
        "docs/pt-BR/COMPATIBILITY.md": ("2.8.0", "personaliz", "capa"),
        "docs/pt-BR/PUBLISHING.md": ("2.8.0", "complianceStatus"),
        "docs/pt-BR/RELEASE.md": ("2.8.0",),
        "docs/pt-BR/SOURCE.md": ("2.8.0", "SOURCE.md"),
        "docs/pt-BR/QUALITY-GATES.md": ("open-blocked",),
    }
    no_dev_docs = ("README.md", "USER-GUIDE.txt", "CHANGELOG.txt", "RELEASE.md",
                   "docs/COMPATIBILITY.md", "THIRD-PARTY.md",
                   "docs/pt-BR/README.md", "docs/pt-BR/USER-GUIDE.txt",
                   "docs/pt-BR/COMPATIBILITY.md", "docs/pt-BR/THIRD-PARTY.md")
    documents = {}
    ok = True
    for rel in REQUIRED_DOCS:
        p = REPO / rel
        text = p.read_text(encoding="utf-8") if p.is_file() else ""
        low = text.lower()
        required = markers.get(rel, ())
        missing = [m for m in required if m.lower() not in low]
        item_ok = p.is_file() and not missing and (rel not in no_dev_docs or "2.8.0 dev" not in low)
        ok &= item_ok
        documents[rel] = {
            "exists": p.is_file(), "sha256": sha256(p) if p.is_file() else "",
            "missingMarkers": missing, "ok": item_ok,
        }
    broken_links = []
    link_re = re.compile(r"!?\[[^\]]*\]\(([^)\s]+)(?:\s+\"[^\"]*\")?\)")
    for rel in ("README.md", "SOURCE.md", "PUBLISHING.md", "THIRD-PARTY.md", "RELEASE.md",
                "CONTRIBUTING.md", "docs/pt-BR/README.md", "docs/pt-BR/THIRD-PARTY.md",
                "docs/pt-BR/PUBLISHING.md", "docs/pt-BR/SOURCE.md"):
        path = REPO / rel
        text = path.read_text(encoding="utf-8")
        for m in link_re.finditer(text):
            target = m.group(1).strip("<>")
            if re.match(r"^(https?://|mailto:|#)", target):
                if "releases/download/v2.7.0/" in target:
                    broken_links.append(f"{rel}: outdated {target}")
                run_match = re.search(r"/releases/download/v2\.8\.0/([^)#?]+)", target)
                if run_match and run_match.group(1) not in RELEASE_ASSETS:
                    broken_links.append(f"{rel}: unknown asset {target}")
                blob_match = re.search(r"/blob/master/([^#?]+)", target)
                if blob_match and not (REPO / blob_match.group(1)).exists():
                    broken_links.append(f"{rel}: missing GitHub blob target {target}")
                continue
            local = target.split("#", 1)[0]
            if local and not (path.parent / urllib.parse.unquote(local)).resolve().exists():
                broken_links.append(f"{rel}: missing {target}")
    raw = json.loads((REPO / "fontes/Assets/changelog.json").read_text(encoding="utf-8"))
    topics = {}
    for lang in ("en", "pt-BR"):
        lines = raw[lang]
        stable = next((i for i, line in enumerate(lines) if line.startswith("2.7.0 — ")), -1)
        topics[lang] = sum(1 for line in lines[:stable] if line.startswith("• ")) if stable > 0 else 0
        if lines[0] != "DiscForge CHD 2.8.0 — 20/12/2026" or topics[lang] != 10:
            ok = False
    for shot in ("conversion.png", "settings.png", "about.png"):
        if not (REPO / "docs/assets/screenshots" / shot).is_file():
            ok = False
    if topics.get("en") != 10 or topics.get("pt-BR") != 10 or broken_links:
        ok = False
    return {
        "phase": "P2.0",
        "generatedAt": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
        "passed": ok,
        "documents": documents,
        "brokenLinks": broken_links,
        "publicDevLabels": any("2.8.0 dev" in (REPO / rel).read_text(encoding="utf-8").lower()
                               for rel in no_dev_docs) if all((REPO / r).is_file() for r in no_dev_docs) else True,
        "releaseTopics": 10 if topics.get("en") == 10 else topics.get("en", 0),
        "changelogTopics": topics,
    }


def update_download_page(release_data: dict) -> None:
    page = REPO / "docs/download.html"
    text = page.read_text(encoding="utf-8")
    sha = release_data["package"]["sha256"].lower()
    size = str(release_data["package"]["bytes"])
    updated = re.sub(r'(id="package-sha256">)[^<]*(<)', rf"\g<1>{sha}\g<2>", text)
    updated = re.sub(r'(id="package-size">)[^<]*(<)', rf"\g<1>{size}\g<2>", updated)
    if updated != text:
        page.write_text(updated, encoding="utf-8")


def pages_check(out_dir: Path, release_data: dict) -> dict:
    docs = REPO / "docs"
    css = (docs / "assets/site.css").read_text(encoding="utf-8")
    css_ok = all(t in css for t in ("color-scheme: dark", "--accent: #a78bfa", "--bg: #0b0913",
                                    ":focus-visible", "prefers-reduced-motion", "@media (max-width: 640px)",
                                    ".skip-link", "grid-template-columns")) and "@import" not in css \
        and "url(http" not in css and (docs / ".nojekyll").is_file()
    pages = {}
    links_ok = True
    a11y_ok = True
    placeholders_ok = True
    no_external = True
    for page, required in PAGES.items():
        p = docs / page
        text = p.read_text(encoding="utf-8") if p.is_file() else ""
        missing = [m for m in required if m not in text]
        page_ok = p.is_file() and not missing
        a11y = (f'<html lang="en">' in text and 'name="viewport"' in text
                and 'name="description"' in text and '<main id="main"' in text
                and 'class="skip-link"' in text and 'aria-current="page"' in text
                and len(re.findall(r"<h1\b", text)) == 1)
        no_ext = "<script" not in text.lower() and not re.search(r"<link[^>]+href=\"https?://", text)
        placeholders = not any(bad.lower() in text.lower() for bad in ("__PACKAGE_", "lorem ipsum", "TODO", "coming soon", "placeholder"))
        local_ok = True
        for attr in re.findall(r'(?:href|src)="([^"]+)"', text):
            if re.match(r"^(https?://|mailto:|#)", attr):
                if "releases/download/v2.7.0/" in attr:
                    local_ok = False
                run_match = re.search(r"/releases/download/v2\.8\.0/([^)#?]+)", attr)
                if run_match and run_match.group(1) not in RELEASE_ASSETS:
                    local_ok = False
                blob = re.search(r"/blob/master/([^#?]+)", attr)
                if blob and not (REPO / blob.group(1)).exists():
                    local_ok = False
                continue
            local = attr.split("#", 1)[0].split("?", 1)[0]
            if local and not (p.parent / local).resolve().exists():
                local_ok = False
        page_ok = page_ok and a11y and no_ext and placeholders and local_ok
        pages[page] = {"ok": page_ok, "missing": missing, "sha256": sha256(p) if p.is_file() else "",
                       "accessibility": a11y, "localLinks": local_ok, "noExternal": no_ext,
                       "noPlaceholders": placeholders}
        links_ok &= local_ok
        a11y_ok &= a11y
        placeholders_ok &= placeholders
        no_external &= no_ext
    download_text = (docs / "download.html").read_text(encoding="utf-8")
    m = re.search(r'id="package-sha256">([0-9a-f]{64})<', download_text)
    checksum_matches = bool(m) and m.group(1) == release_data["package"]["sha256"]
    # Headless Edge render screenshots for each page.
    shots_dir = out_dir / "pages-shots"
    if shots_dir.exists():
        shutil.rmtree(shots_dir)
    shots_dir.mkdir(parents=True, exist_ok=True)
    edge_candidates = [
        Path(r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"),
        Path(r"C:\Program Files\Microsoft\Edge\Application\msedge.exe"),
    ]
    edge = next((p for p in edge_candidates if p.is_file()), None)
    headless = {"engine": str(edge) if edge else "missing", "screenshots": {}}
    if edge:
        profile_tmp = Path(tempfile.mkdtemp(prefix="discforge-edge-profile-"))
        try:
            for page in PAGES:
                out_png = shots_dir / (Path(page).stem + ".png")
                cmd = [
                    str(edge), "--headless=new", "--disable-gpu", "--hide-scrollbars",
                    "--no-first-run", "--disable-extensions", "--disable-background-networking",
                    "--disable-features=msEdgeFirstRunExperience", "--window-size=1440,960",
                    "--virtual-time-budget=1500", f"--user-data-dir={profile_tmp}",
                    f"--screenshot={out_png}", (docs / page).resolve().as_uri(),
                ]
                cp = subprocess.run(cmd, capture_output=True, timeout=90)
                if out_png.is_file() and out_png.stat().st_size > 5000:
                    st = png_stats(out_png)
                    headless["screenshots"][page] = {
                        "sha256": sha256(out_png), "bytes": out_png.stat().st_size,
                        "width": st.get("width", 0), "height": st.get("height", 0),
                        "nonBlank": st.get("nonBlank", False), "returnCode": cp.returncode,
                    }
                else:
                    headless["screenshots"][page] = {"ok": False, "returnCode": cp.returncode,
                                                     "stderr": (cp.stderr or "")[-300:]}
        finally:
            shutil.rmtree(profile_tmp, ignore_errors=True)
    headless_ok = len(headless["screenshots"]) == len(PAGES) and all(
        v.get("nonBlank") is True and v.get("width", 0) >= 1000 and v.get("height", 0) >= 700
        for v in headless["screenshots"].values())
    passed = (all(v["ok"] for v in pages.values()) and css_ok and links_ok and a11y_ok
              and placeholders_ok and no_external and checksum_matches and headless_ok
              and all((docs / "assets/screenshots" / n).is_file() for n in ("conversion.png", "settings.png", "about.png")))
    return {
        "phase": "P2.0",
        "generatedAt": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
        "passed": passed,
        "pages": pages,
        "cssAndAccessibility": css_ok and a11y_ok,
        "linkChecks": links_ok and all(v["localLinks"] for v in pages.values()),
        "placeholderChecks": placeholders_ok,
        "noExternalFrameworks": no_external and css_ok,
        "downloadChecksumMatchesPackage": checksum_matches,
        "downloadChecksum": m.group(1) if m else "",
        "headless": headless,
    }


def compliance_check(release_data: dict) -> dict:
    comp = json.loads((REPO / "fontes/licenses/COMPONENTS.json").read_text(encoding="utf-8"))
    sbom = json.loads((REPO / "fontes/licenses/SBOM.json").read_text(encoding="utf-8"))
    pinned = {
        "fontes/tools/chdman-amd-zen3.exe": "a0ad59cbd71828af97172c0779a37a15166f80e0a8d5c0bb1b7d33be93786122",
        "fontes/tools/chdman-x64.exe": "284a40208b1f46f5b25d963d5119bb051848baa803aa95fc678e9ec5d2b4dc54",
        "fontes/tools/chd-v4.exe": "8e11a69929a8e833f632d1959b1aae1d2cfcc1d9c4c181473bfd7f2ede6458b0",
    }
    comp_components = {c.get("file"): c for c in comp.get("components", []) if c.get("file")}
    comp_ok = all(comp_components.get(rel, {}).get("sha256") == h
                  and (REPO / rel).is_file() and sha256(REPO / rel) == h
                  for rel, h in pinned.items())
    sbom_hashes = {h.get("content") for c in sbom.get("components", []) for h in c.get("hashes", [])
                   if h.get("alg") == "SHA-256"}
    sbom_ok = all(h in sbom_hashes for h in pinned.values())
    en = (REPO / "THIRD-PARTY.md").read_text(encoding="utf-8")
    pt = (REPO / "docs/pt-BR/THIRD-PARTY.md").read_text(encoding="utf-8")
    notice = (REPO / "fontes/licenses/MAME-NOTICE.txt").read_text(encoding="utf-8")
    publish = (REPO / "Publish.ps1").read_text(encoding="utf-8")
    third_ok = ("open blocker" in en.lower() and "xlenore" in en.lower()
                and "open-blocked" in en.lower())
    third_pt = ("aberta" in pt.lower() and "xlenore" in pt.lower() and "open-blocked" in pt.lower())
    blockers = [
        "G8/MAME: GPL-2.0/third-party redistribution and legal review of the chdman/chd-v4 binaries and published corresponding-source availability are not complete.",
        "Metadata/cover sources: PSX Data Center and xlenore repositories have no verified redistribution license; optional sidecar cover saving is not a redistribution grant.",
    ]
    covered_zip = release_data.get("cleanContentChecks", {}).get("noCorrespondingSourceInsideZip") is True
    result = {
        "phase": "P2.0",
        "generatedAt": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
        "complianceStatus": comp.get("complianceStatus"),
        "legalClearance": False,
        "remainingBlockers": blockers,
        "components": {"version": comp.get("applicationVersion"), "status": comp.get("complianceStatus"),
                       "hashesOk": comp_ok},
        "sbom": {"version": sbom.get("metadata", {}).get("component", {}).get("version"),
                 "status": next((p.get("value") for p in sbom.get("metadata", {}).get("properties", [])
                                 if p.get("name") == "discforge:complianceStatus"), ""),
                 "versionMatches": sbom.get("metadata", {}).get("component", {}).get("version") == "2.8.0",
                 "hashesOk": sbom_ok},
        "thirdParty": {"en": third_ok, "pt": third_pt, "licenseMarkers": "license" in en.lower()
                       and "licen" in pt.lower(), "wrapperHash": pinned["fontes/tools/chd-v4.exe"] in en
                       and pinned["fontes/tools/chd-v4.exe"] in pt,
                       "mameCommit": "babdfe4c79c631064c0fa7c25fec135add75ad85" in en,
                       "xlenore": "xlenore" in en and "xlenore" in pt},
        "mameNotice": {"openBlocked": "OPEN-BLOCKED" in notice or "open-blocked" in notice.lower(),
                       "hasP20": "P2.0" in notice and "2.8.0" in notice,
                       "hasA5da980": "a5da980" in notice,
                       "hashes": pinned["fontes/tools/chdman-amd-zen3.exe"] in notice
                       and pinned["fontes/tools/chdman-x64.exe"] in notice
                       and pinned["fontes/tools/chd-v4.exe"] in notice},
        "correspondingSourcePrepared": release_data.get("correspondingSource", {}).get("requiredFilesPresent") is True
        and release_data.get("correspondingSource", {}).get("sha256SumsVerified") is True,
        "correspondingSourceInPortableZip": not covered_zip,
        "publicationGuard": "complianceStatus -ne 'cleared'" in publish
        and "corresponding-source.zip" in publish,
        "coverSourcesOpen": any(s.get("licenseStatus", "").startswith("open-blocked")
                                for s in comp.get("onlineSources", [])),
        "notLegalClearance": "not legal clearance" in comp.get("complianceNotice", "").lower()
        or "not legal clearance" in notice.lower(),
    }
    result["passed"] = (
        result["complianceStatus"] == "open-blocked" and result["components"]["version"] == "2.8.0"
        and result["components"]["status"] == "open-blocked" and comp_ok
        and result["sbom"]["version"] == "2.8.0" and result["sbom"]["status"] == "open-blocked"
        and result["sbom"]["versionMatches"] and sbom_ok
        and third_ok and third_pt and result["thirdParty"]["wrapperHash"]
        and result["thirdParty"]["mameCommit"] and result["thirdParty"]["xlenore"]
        and result["mameNotice"]["openBlocked"] and result["mameNotice"]["hasP20"]
        and result["mameNotice"]["hasA5da980"] and result["mameNotice"]["hashes"]
        and result["correspondingSourcePrepared"] and not result["correspondingSourceInPortableZip"]
        and result["publicationGuard"] and result["coverSourcesOpen"] and result["notLegalClearance"]
    )
    return result


def privacy_scan() -> list[str]:
    patterns = [re.compile(p) for p in (
        "E:" + r"\\torrent", "C:" + r"\\Users\\" + "andre",
        "C:" + "/Users/" + "andre", "ghp" + r"_[A-Za-z0-9]{20,}",
        "gho" + r"_[A-Za-z0-9]{20,}", r"-----BEGIN (?:RSA |EC |OPENSSH )?PRIVATE KEY-----",
    )]
    out = run(["git", "ls-files"]).stdout + run(["git", "ls-files", "--others", "--exclude-standard"]).stdout
    files = sorted({line.strip() for line in out.splitlines() if line.strip()})
    problems = []
    skip_ext = {".exe", ".dll", ".png", ".ico", ".7z", ".zip", ".gz", ".tar", ".pdb"}
    for rel in files:
        if rel.startswith("versions/") or "/__pycache__/" in rel or rel.endswith((".log", ".pyc")):
            problems.append(f"non-ignored local file: {rel}")
            continue
        if rel.lower().endswith((".iso", ".chd", ".cue")) or rel.lower().endswith("/preferences.json"):
            problems.append(f"user/game data candidate: {rel}")
            continue
        p = REPO / rel
        if not p.is_file() or p.suffix.lower() in skip_ext or p.stat().st_size > 2_000_000:
            continue
        txt = p.read_text(encoding="utf-8", errors="ignore")
        for rx in patterns:
            if rx.search(txt):
                problems.append(f"{rel}: {rx.pattern}")
                break
    return problems


def cleanup_report(work: Path) -> dict:
    removed = []
    p11 = REPO / "versions/DEV/p11"
    p11_record = work / "cleanup-p11.json"
    if p11.exists():
        files = [p for p in p11.rglob("*") if p.is_file()]
        dirs = [p for p in p11.rglob("*") if p.is_dir()]
        size = sum(p.stat().st_size for p in files)
        shutil.rmtree(p11)
        d = {"path": "versions/DEV/p11", "files": len(files), "directories": len(dirs),
             "bytes": size}
        write_json(p11_record, d)
        removed.append({**d, "reason": "Obsolete P1.1 real-game benchmark/test staging under ignored versions/DEV/p11; synthetic fixtures remain in BuildTools/Tests/fixtures/p11 and no test/gate reads this directory."})
    elif p11_record.is_file() and not p11.exists():
        d = json.loads(p11_record.read_text(encoding="utf-8-sig"))
        removed.append({**d, "reason": "Obsolete P1.1 real-game benchmark/test staging under ignored versions/DEV/p11; synthetic fixtures remain in BuildTools/Tests/fixtures/p11 and no test/gate reads this directory."})
    prev = REPO / "versions/DEV/application.previous"
    prev_record = work / "cleanup-previous.json"
    if prev.exists():
        files = [p for p in prev.rglob("*") if p.is_file()]
        size = sum(p.stat().st_size for p in files)
        shutil.rmtree(prev, ignore_errors=True)
        d = {"path": "versions/DEV/application.previous", "files": len(files),
             "directories": 0, "bytes": size}
        write_json(prev_record, d)
        removed.append({**d, "reason": "Previous P1.8 DEV application backup; current validated DEV application remains and promotion creates a fresh backup."})
    elif prev_record.is_file() and not prev.exists():
        d = json.loads(prev_record.read_text(encoding="utf-8-sig"))
        removed.append({**d, "reason": d.get("reason", "Obsolete previous DEV application backup.")})
    baseline = json.loads((REPO / "versions/DEV/p101/production-2.7.0-baseline.json").read_text(encoding="utf-8"))
    priv = privacy_scan()
    freed = sum(item["bytes"] for item in removed)
    result = {
        "phase": "P2.0",
        "generatedAt": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
        "passed": bool(removed) and freed > 0 and not priv,
        "removed": removed,
        "removedCount": len(removed),
        "removedFiles": sum(item["files"] for item in removed),
        "freedBytes": freed,
        "freedMiB": round(freed / (1024 * 1024), 2),
        "preserved": ["versions/2.7.0", "versions/DEV/application", "versions/DEV/data",
                      "versions/DEV/p101", "versions/DEV/p13-p14", "versions/DEV/p15-p16",
                      "versions/DEV/p161", "versions/DEV/p162", "versions/DEV/p17", "versions/DEV/p18"],
        "productionFiles": baseline.get("fileCount"),
        "productionBytes": baseline.get("totalBytes"),
        "productionBaselineMatches": baseline.get("fileCount") == 571,
        "privateScanClean": not priv,
        "privateScanProblems": priv,
        "note": "Post-promotion removal of the fresh DEV backup and staging is recorded in post-promotion-cleanup.json by validate_p20.py.",
    }
    return result


def gate_coverage() -> dict:
    p18_gate = json.loads((REPO / "versions/DEV/p18/dev-gate-report.json").read_text(encoding="utf-8"))
    return {
        "phase": "P2.0",
        "generatedAt": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
        "p18Gate": {"phase": "P1.8", "checks": len(p18_gate.get("checks", {}))},
        "p18Preserved": sorted(p18_gate.get("checks", {})),
        "p20Added": P20_ADDED_CHECKS,
        "p20TargetAtLeast": 65,
        "explanation": "All 55 P1.8 gate check names are preserved; P1.8 historical evidence remains under versions/DEV/p18. P2.0 adds 10 release/stage/package/fresh-install/screenshots/docs/pages/compliance/cleanup/spec/gate-coverage controls.",
        "passed": p18_gate.get("overall") == "PASS" and len(p18_gate.get("checks", {})) == 55
        and len(P20_ADDED_CHECKS) == 10,
    }


def release_plan() -> dict:
    status_out = run(["git", "status", "--porcelain=v1", "--untracked-files=all"]).stdout
    entries = []
    for line in status_out.splitlines():
        if len(line) < 4:
            continue
        code = line[:2]
        path = line[3:].strip()
        if path.startswith("versions/"):
            continue
        entries.append({"status": code.strip() or "??", "path": path})
    assets = [
        f"DiscForge-CHD-{VERSION}-win-x64.zip",
        f"DiscForge-CHD-{VERSION}-source.zip",
        f"DiscForge-CHD-{VERSION}-corresponding-source.zip",
        f"DiscForge-CHD-{VERSION}-manifest.txt",
        "SHA256.txt",
    ]
    return {
        "phase": "P2.0",
        "generatedAt": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
        "version": VERSION,
        "branch": run(["git", "symbolic-ref", "--short", "HEAD"]).stdout.strip(),
        "head": run(["git", "rev-parse", "HEAD"]).stdout.strip(),
        "origin": run(["git", "remote", "get-url", "origin"]).stdout.strip(),
        "commitPerformed": False,
        "pushPerformed": False,
        "tagPerformed": False,
        "releasePublished": False,
        "blockedUntilOwnerApproval": True,
        "publicationBlockedByCompliance": True,
        "commitMessageSuggestion": "DiscForge CHD 2.8.0: clean release, documentation and GitHub Pages",
        "commitPaths": [e["path"] for e in entries],
        "changeEntries": entries,
        "releaseAssets": assets,
        "releaseTag": f"v{VERSION}",
        "releaseNotesFile": "RELEASE.md",
        "pagesPlan": "Enable GitHub Pages from master branch /docs (docs/.nojekyll static site) after authorized release; no deployment workflow added.",
        "blockers": [
            "Owner final approval (no commit/push/merge/tag/release yet)",
            "G8/MAME source-offer/legal review and cover-source permissions remain open-blocked",
        ],
    }


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--app-dev", default=str(REPO / "versions/DEV.staging/application/DiscForge-CHD.exe"))
    parser.add_argument("--out", default=str(REPO / "versions/DEV/p20"))
    parser.add_argument("--skip-headless", action="store_true")
    args = parser.parse_args()
    dev_app = Path(args.app_dev).resolve()
    out = Path(args.out).resolve()
    out.mkdir(parents=True, exist_ok=True)
    if not dev_app.is_file():
        print(f"missing DEV staging app: {dev_app}", file=sys.stderr)
        return 2
    folder = REPO / "versions" / VERSION
    zip_path = folder / f"DiscForge-CHD-{VERSION}-win-x64.zip"
    if not (folder / "application/DiscForge-CHD.exe").is_file() or not zip_path.is_file():
        print(f"missing stable package: {zip_path}", file=sys.stderr)
        return 2

    release = release_checks(dev_app, out)
    write_json(out / "release-check.json", release)
    if not release["passed"]:
        print("P20_EVIDENCE_FAILED release checks", file=sys.stderr)
        return 1

    fresh = fresh_install(zip_path, out / "fresh-install.json", out)
    if not fresh["passed"]:
        print("P20_EVIDENCE_FAILED fresh install", file=sys.stderr)
        return 1

    stable_app = folder / "application/DiscForge-CHD.exe"
    ui = ui_capture(stable_app, out)
    write_json(out / "ui-capture.json", ui)
    if not ui["passed"]:
        print("P20_EVIDENCE_FAILED ui capture", file=sys.stderr)
        return 1

    docs = docs_check()
    write_json(out / "docs-check.json", docs)
    if not docs["passed"]:
        print("P20_EVIDENCE_FAILED docs", file=sys.stderr)
        return 1

    if args.skip_headless:
        pages = {"phase": "P2.0", "passed": False, "skipped": True}
    else:
        update_download_page(release)
        pages = pages_check(out, release)
    write_json(out / "pages-check.json", pages)
    if not pages.get("passed"):
        print("P20_EVIDENCE_FAILED pages", file=sys.stderr)
        return 1

    comp = compliance_check(release)
    write_json(out / "compliance-check.json", comp)
    if not comp["passed"]:
        print("P20_EVIDENCE_FAILED compliance", file=sys.stderr)
        return 1

    cleanup = cleanup_report(out)
    write_json(out / "cleanup-report.json", cleanup)
    if not cleanup["passed"]:
        print("P20_EVIDENCE_FAILED cleanup/privacy", file=sys.stderr)
        return 1

    cov = gate_coverage()
    write_json(out / "gate-coverage.json", cov)
    if not cov["passed"]:
        print("P20_EVIDENCE_FAILED gate coverage", file=sys.stderr)
        return 1

    plan = release_plan()
    write_json(out / "release-plan.json", plan)

    gate_generated = {"evidence-manifest.json", "suite-report.json", "suite-output.txt",
                      "dev-gate-report.json", "build-staging.log",
                      "post-promotion-cleanup.json"}
    files = {}
    for p in sorted(out.rglob("*")):
        if not p.is_file():
            continue
        rel = p.relative_to(out).as_posix()
        if p.name in gate_generated or rel.startswith("_isolated"):
            continue
        files[rel] = {"size": p.stat().st_size, "sha256": sha256(p)}
    manifest = {
        "phase": "P2.0",
        "generatedAt": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
        "sourceFingerprint": p101_common.source_fingerprint(REPO),
        "appSha256": sha256(dev_app),
        "appDllSha256": sha256(dev_app.parent / "app/DiscForge-CHD.dll"),
        "complianceStatus": "open-blocked",
        "count": len(files),
        "totalBytes": sum(v["size"] for v in files.values()),
        "files": files,
    }
    write_json(out / "evidence-manifest.json", manifest)
    print(json.dumps({
        "passed": True, "out": str(out), "version": VERSION,
        "packageBytes": release["package"]["bytes"], "packageSha256": release["package"]["sha256"],
        "freshInstall": fresh["passed"], "uiScreenshots": len(ui["screenshots"]),
        "pagesHeadless": len(pages.get("headless", {}).get("screenshots", {})),
        "evidenceFiles": manifest["count"], "evidenceBytes": manifest["totalBytes"],
        "freedBytes": cleanup["freedBytes"],
    }, indent=2))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
