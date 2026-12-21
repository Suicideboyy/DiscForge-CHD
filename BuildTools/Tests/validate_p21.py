#!/usr/bin/env python3
"""P2.1 post-publication validation gate (read-only).

Verifies the repository/Git state, objective compliance, full suite result,
GitHub release/tag/assets, live GitHub Pages pages, local production 2.8.0
installation (published ZIP, shortcut, isolated startup, 2.7.0/data preserved)
and the separate DEV installation/shortcut/data. Writes ignored evidence under
versions/DEV/p21/release-validation.json and prints PASS/FAIL per check.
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
import urllib.error
import urllib.parse
import urllib.request
import xml.etree.ElementTree as ET
import zipfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[1]
sys.path.insert(0, str(HERE))
sys.path.insert(0, str(HERE / "suite"))
import verify_compliance  # noqa: E402
from suite.isolated_desktop import resolve_shortcut, run_on_isolated_desktop  # noqa: E402

VERSION = "2.8.0"
TAG = "v" + VERSION
REPO_SLUG = "Suicideboyy/DiscForge-CHD"
RELEASE_ASSETS = (
    f"DiscForge-CHD-{VERSION}-win-x64.zip",
    f"DiscForge-CHD-{VERSION}-manifest.txt",
    f"DiscForge-CHD-{VERSION}-source.zip",
    f"DiscForge-CHD-{VERSION}-corresponding-source.zip",
    "SHA256.txt",
)
PAGES = {
    "index.html": ("DiscForge CHD", "Download version 2.8.0", "PlayStation"),
    "features.html": ("Features", "Conversion profiles", "CHDman"),
    "download.html": ("Download DiscForge CHD 2.8.0", "DiscForge-CHD-2.8.0-win-x64.zip", "System requirements"),
    "documentation.html": ("Documentation", "Installation", "Settings"),
    "changelog.html": ("Changelog", "2.8.0", "Redesigned and responsive user interface."),
    "about.html": ("About DiscForge CHD", "Licenses", "Corresponding source"),
}
EXPECTED_PAGE_ASSETS = {
    "assets/site.css",
    "assets/discforge-logo.png",
    "assets/screenshots/conversion.png",
    "assets/screenshots/settings.png",
    "assets/screenshots/about.png",
}


def sha256(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as handle:
        for chunk in iter(lambda: handle.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def run(cmd: list[str], cwd: Path | None = None, timeout: int = 120) -> subprocess.CompletedProcess:
    return subprocess.run(cmd, cwd=str(cwd or REPO), capture_output=True, text=True,
                          encoding="utf-8", errors="replace", timeout=timeout)


def snapshot_tree(root: Path) -> dict[str, dict[str, object]]:
    out: dict[str, dict[str, object]] = {}
    if root.is_dir():
        for path in sorted(root.rglob("*")):
            if path.is_file():
                out[path.relative_to(root).as_posix()] = {
                    "size": path.stat().st_size, "sha256": sha256(path)}
    return out


def app_version(repo: Path) -> str:
    root = ET.parse(repo / "Directory.Build.props").getroot()
    return (root.findtext("./PropertyGroup/DiscForgeVersion") or "").strip()


def update_shortcut(desktop: Path, app: Path, name: str, description: str) -> Path:
    lnk = desktop / f"{name}.lnk"
    target = (app / "DiscForge-CHD.exe").resolve()
    icon = (app / "app/Assets/discforge.ico").resolve()
    body = (
        "$ErrorActionPreference='Stop'\n"
        "$sh=New-Object -ComObject WScript.Shell\n"
        f"$s=$sh.CreateShortcut('{str(lnk).replace(chr(39), chr(39)*2)}')\n"
        f"$s.TargetPath='{str(target).replace(chr(39), chr(39)*2)}'\n"
        f"$s.WorkingDirectory='{str(app.resolve()).replace(chr(39), chr(39)*2)}'\n"
        f"$s.IconLocation='{str(icon).replace(chr(39), chr(39)*2)},0'\n"
        f"$s.Description='{description}'\n"
        "$s.WindowStyle=1\n"
        "$s.Save()\n"
    )
    work = Path(tempfile.mkdtemp(prefix="discforge-p21-lnk-"))
    try:
        script = work / "make.ps1"
        script.write_text(body, encoding="utf-8-sig")
        cp = subprocess.run(["powershell.exe", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass",
                             "-File", str(script)], capture_output=True, text=True, timeout=60)
        if cp.returncode != 0 or not lnk.is_file():
            raise RuntimeError(f"shortcut creation failed: {cp.stdout} {cp.stderr}")
        return lnk
    finally:
        shutil.rmtree(work, ignore_errors=True)


def launch_shortcut_startup(lnk: Path, work_dir: Path, report_path: Path,
                            target_dir: Path, data_dir: Path) -> tuple[int, str]:
    ps = Path(os.environ.get("SystemRoot", r"C:\Windows")) / "System32/WindowsPowerShell/v1.0/powershell.exe"
    script = ("$ErrorActionPreference='Stop';"
              "$p=Start-Process -FilePath $env:DF_LNK -ArgumentList @('--startup-check',$env:DF_REPORT) "
              "-Wait -PassThru; exit $p.ExitCode")
    env = os.environ.copy()
    env["DF_LNK"] = str(lnk)
    env["DF_REPORT"] = str(report_path)
    env["CHDOPT_DATA_ROOT"] = str(data_dir)
    env["CHDOPT_TEST_CACHE"] = str(work_dir / "cache")
    rc = run_on_isolated_desktop(
        ps, ["-NoProfile", "-NonInteractive", "-WindowStyle", "Hidden", "-Command", script],
        cwd=target_dir, env=env, timeout=120)
    text = report_path.read_text(encoding="utf-8", errors="replace") if report_path.is_file() else ""
    return rc, text


def check_shortcut(lnk: Path, app: Path, expected_version: str, evidence: Path,
                   label: str) -> tuple[bool, str, dict]:
    info = resolve_shortcut(lnk)
    expected_target = (app / "DiscForge-CHD.exe").resolve()
    expected_icon = str((app / "app/Assets/discforge.ico").resolve()) + ",0"
    meta_ok = (Path(info["target"]).resolve() == expected_target
               and Path(info["working_directory"]).resolve() == app.resolve()
               and info["icon"].lower() == expected_icon.lower())
    startup_ok = False
    detail = ""
    work = Path(tempfile.mkdtemp(prefix=f"discforge-p21-{label}-"))
    try:
        data_dir = work / "data"
        data_dir.mkdir()
        report_path = work / "startup.txt"
        rc, text = launch_shortcut_startup(lnk, work, report_path, app, data_dir)
        (evidence / f"{label}-startup.txt").write_text(text, encoding="utf-8")
        version_line = next((line for line in text.splitlines() if line.startswith("Version=")), "")
        stage_line = next((line for line in text.splitlines() if line.startswith("Stage=")), "")
        pref_line = next((line for line in text.splitlines() if line.startswith("Preferences=")), "")
        pref_isolated = str(data_dir.resolve()).lower() in pref_line.lower()
        if expected_version.endswith("DEV"):
            version_ok = version_line == "Version=2.8.0 DEV" and stage_line == "Stage=DEV"
        else:
            version_ok = version_line == "Version=2.8.0" and stage_line == "Stage="
        startup_ok = (rc == 0 and meta_ok and "StartupCheck=OK" in text
                      and "Maximized=True" in text and "State=Maximized" in text
                      and version_ok and "ProfileCount=6" in text
                      and "CustomProfiles=0" in text and "Fresh=True" in text
                      and ("Input=\n" in (text + "\n")) and ("Output=\n" in (text + "\n"))
                      and "Running=False" in text and "WebView2=Not used (native charts)" in text
                      and pref_isolated)
        detail = (f"rc={rc} meta={meta_ok} version={version_line or '?'} stage={stage_line or '?'} "
                  f"maximized={'Maximized=True' in text} profiles6={'ProfileCount=6' in text} "
                  f"isolatedPrefs={pref_isolated}")
    finally:
        shutil.rmtree(work, ignore_errors=True)
    return meta_ok, detail, info


def http_get(url: str, timeout: int = 30) -> tuple[int, bytes, str]:
    req = urllib.request.Request(url, headers={"User-Agent": "DiscForge-CHD-P2.1-validator"})
    try:
        with urllib.request.urlopen(req, timeout=timeout) as resp:
            return resp.status, resp.read(), resp.headers.get("Content-Type", "")
    except urllib.error.HTTPError as exc:
        return exc.code, exc.read(), ""


def http_get_retry(url: str, attempts: int = 4, timeout: int = 30) -> tuple[int, bytes, str]:
    last = (0, b"", "")
    for attempt in range(attempts):
        last = http_get(url, timeout=timeout)
        if last[0] == 200:
            return last
        if attempt + 1 < attempts:
            time.sleep(3)
    return last


def edge_screenshot(url: str, output: Path, work: Path, timeout: int = 60) -> tuple[bool, dict]:
    candidates = [
        Path(os.environ.get("ProgramFiles(x86)", r"C:\Program Files (x86)")) / "Microsoft/Edge/Application/msedge.exe",
        Path(os.environ.get("ProgramFiles", r"C:\Program Files")) / "Microsoft/Edge/Application/msedge.exe",
    ]
    edge = next((p for p in candidates if p.is_file()), None)
    if edge is None:
        return False, {"error": "msedge missing"}
    profile = work / ("edge-profile-" + hashlib.sha256(url.encode()).hexdigest()[:12])
    args = [str(edge), "--headless=new", "--disable-gpu", "--hide-scrollbars", "--no-first-run",
            "--no-default-browser-check", "--disable-extensions", "--window-size=1440,900",
            f"--user-data-dir={profile}", f"--screenshot={output}", url]
    try:
        cp = subprocess.run(args, capture_output=True, text=True, timeout=timeout)
        return output.is_file() and output.stat().st_size > 5000, {
            "returnCode": cp.returncode, "bytes": output.stat().st_size if output.is_file() else 0,
            "output": str(output)}
    finally:
        shutil.rmtree(profile, ignore_errors=True)


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--repo", default=str(REPO))
    parser.add_argument("--published-dir", default=str(REPO / "versions/DEV/p21/published"))
    parser.add_argument("--report", default=str(REPO / "versions/DEV/p21/release-validation.json"))
    args = parser.parse_args()
    repo = Path(args.repo).resolve()
    evidence = repo / "versions/DEV/p21"
    evidence.mkdir(parents=True, exist_ok=True)
    published = Path(args.published_dir).resolve()
    checks: dict[str, dict] = {}
    errors: list[str] = []

    def check(name: str, ok: bool, detail: str) -> None:
        checks[name] = {"ok": bool(ok), "detail": detail}
        if not ok:
            errors.append(f"{name}: {detail}")

    # 1. Repository and compliance policy.
    try:
        version = app_version(repo)
        check("version_is_2_8_0", version == VERSION, f"version={version}")
        branch = run(["git", "rev-parse", "--abbrev-ref", "HEAD"]).stdout.strip()
        head = run(["git", "rev-parse", "HEAD"]).stdout.strip()
        master = run(["git", "rev-parse", "master"]).stdout.strip()
        tag_commit = run(["git", "rev-list", "-n", "1", f"refs/tags/{TAG}"]).stdout.strip()
        origin_master = run(["git", "rev-parse", "origin/master"]).stdout.strip()
        origin_dev = run(["git", "rev-parse", "origin/dev"]).stdout.strip()
        remote_tag = run(["git", "ls-remote", "--tags", "origin", f"refs/tags/{TAG}"]).stdout.split()
        status = run(["git", "status", "--porcelain"]).stdout.strip()
        tag_is_ancestor = run(["git", "merge-base", "--is-ancestor", tag_commit, head]).returncode == 0
        check("git_branch_and_clean", branch == "dev" and not status, f"branch={branch} dirty={bool(status)}")
        check("git_tag_release_commit",
              bool(head) and master == origin_master == tag_commit and origin_dev == head
              and tag_is_ancestor,
              f"head={head[:12]} master={master[:12]} tag={tag_commit[:12]} "
              f"originMaster={origin_master[:12]} originDev={origin_dev[:12]} "
              f"tagAncestorOfDev={tag_is_ancestor}")
        check("git_tag_pushed", bool(remote_tag) and remote_tag[0].startswith(tag_commit),
              f"lsRemote={remote_tag[:2]}")
        comp = json.loads((repo / "fontes/licenses/COMPONENTS.json").read_text(encoding="utf-8"))
        sbom = json.loads((repo / "fontes/licenses/SBOM.json").read_text(encoding="utf-8"))
        props = {p.get("name"): p.get("value") for p in sbom.get("metadata", {}).get("properties", [])}
        check("compliance_cleared", comp.get("complianceStatus") == "cleared"
              and props.get("discforge:complianceStatus") == "cleared"
              and "open-blocked" not in (repo / "fontes/licenses/SBOM.json").read_text(encoding="utf-8").lower(),
              f"components={comp.get('complianceStatus')} sbom={props.get('discforge:complianceStatus')}")
        summary = verify_compliance.verify_repo(repo, require_bundle=True)
        check("objective_compliance_verifier", summary.get("passed") is True,
              f"components={summary.get('components')} licenses={summary.get('licenses')} "
              f"bundle={summary.get('sourceBundle', {}).get('checked')}")
        agents = (repo / "AGENTS.md").read_text(encoding="utf-8").lower()
        markers = ("compliance and publication policy",
                   "dev builds and local validation do not depend on publication gates",
                   "components previously verified do not require a new audit",
                   "publication is blocked only for a concrete non-compliance")
        check("permanent_policy_in_agents", all(m in agents for m in markers), "policy markers checked")
    except Exception as exc:
        check("repo_policy_compliance", False, f"{type(exc).__name__}: {exc}")

    # 2. Suite and DEV checkpoint evidence.
    try:
        suite = json.loads((evidence / "suite-report.json").read_text(encoding="utf-8"))
        counts = suite.get("counts", {})
        check("suite_245_pass", suite.get("exit_code") == 0 and counts == {"PASS": 245}
              and suite.get("total_tests") == 245, f"exit={suite.get('exit_code')} counts={counts}")
        promote = json.loads((evidence / "dev-promotion.json").read_text(encoding="utf-8"))
        dev_app = repo / "versions/DEV/application"
        dev_snap = snapshot_tree(dev_app)
        check("dev_checkpoint_promoted",
              promote.get("passed") is True and promote.get("files") == len(dev_snap)
              and promote.get("bytes") == sum(int(v["size"]) for v in dev_snap.values())
              and promote.get("dataPreserved") is True and promote.get("dataFiles") == 45
              and len(snapshot_tree(repo / "versions/DEV/data")) == 45,
              f"files={len(dev_snap)} dataFiles={promote.get('dataFiles')}")
        desktop = Path(os.environ.get("USERPROFILE", str(Path.home()))) / "Desktop"
        dev_links = [p for p in desktop.iterdir() if p.is_file() and p.suffix.lower() == ".lnk"
                     and p.stem.lower() == "discforge chd dev"]
        check("single_dev_shortcut", len(dev_links) == 1, f"links={[p.name for p in dev_links]}")
        dev_meta_ok, dev_detail, dev_info = check_shortcut(
            desktop / "DiscForge CHD DEV.lnk", dev_app, "2.8.0 DEV", evidence, "dev")
        check("dev_shortcut_metadata_and_isolated_startup", dev_meta_ok and "rc=0" in dev_detail
              and "meta=True" in dev_detail and "version=Version=2.8.0 DEV" in dev_detail
              and "maximized=True" in dev_detail and "profiles6=True" in dev_detail,
              dev_detail)
    except Exception as exc:
        check("suite_and_dev_checkpoint", False, f"{type(exc).__name__}: {exc}")

    # 3. Published release assets and GitHub Release metadata.
    release_info: dict = {}
    try:
        local_dir = repo / "versions/2.8.0"
        local_release = verify_compliance.verify_release(local_dir, VERSION)
        check("local_release_assets_verified", local_release.get("passed") is True
              and local_release.get("assetCount") == 4,
              f"assets={local_release.get('assetCount')}+SHA256.txt "
              f"packageFiles={local_release.get('package', {}).get('files')}")
        local_sha_map = {}
        for line in (local_dir / "SHA256.txt").read_text(encoding="utf-8").splitlines():
            if line.strip():
                h, name = line.split(None, 1)
                local_sha_map[name.strip()] = h.lower()
        published_hashes = {}
        for name in RELEASE_ASSETS:
            p = published / name
            if not p.is_file():
                published_hashes[name] = None
                continue
            actual = sha256(p)
            ok = actual == sha256(local_dir / name)
            if name != "SHA256.txt":
                ok = ok and actual == local_sha_map.get(name)
            else:
                ok = ok and p.read_bytes() == (local_dir / "SHA256.txt").read_bytes()
            published_hashes[name] = {"sha256": actual, "bytes": p.stat().st_size, "matchesLocal": ok}
        check("published_assets_downloaded_and_verified",
              all(v and v["matchesLocal"] for v in published_hashes.values()),
              json.dumps({k: (v["bytes"] if v else None) for k, v in published_hashes.items()}))
        cp = run(["gh", "release", "view", TAG, "--repo", REPO_SLUG,
                  "--json", "name,tagName,isDraft,isPrerelease,body,url,assets"])
        if cp.returncode != 0:
            raise RuntimeError(f"gh release view failed: {cp.stderr[-300:]}")
        rel = json.loads(cp.stdout)
        release_info = {"name": rel.get("name"), "tag": rel.get("tagName"), "url": rel.get("url"),
                        "assets": [{"name": a.get("name"), "size": a.get("size"),
                                    "digest": a.get("digest", "")} for a in rel.get("assets", [])]}
        remote_assets = {a.get("name"): a for a in rel.get("assets", [])}
        assets_ok = (set(remote_assets) == set(RELEASE_ASSETS)
                     and all(remote_assets[n].get("size") == (local_dir / n).stat().st_size
                             for n in RELEASE_ASSETS))
        body = rel.get("body") or ""
        highlight_block = body.split("## Highlights", 1)[-1].split("## ", 1)[0] if "## Highlights" in body else ""
        topics = [line for line in highlight_block.splitlines() if line.startswith("- ")]
        body_ok = (len(topics) == 10 and "Redesigned and responsive user interface" in body
                   and "Real-time progress, activity log and system telemetry" in body
                   and "2.8.0 DEV" not in body and "DiscForge-CHD-2.8.0-win-x64.zip" in body)
        check("github_release_metadata_assets_notes",
              rel.get("name") == f"DiscForge CHD {VERSION}" and rel.get("tagName") == TAG
              and rel.get("isDraft") is False and rel.get("isPrerelease") is False
              and assets_ok and body_ok,
              f"name={rel.get('name')} assets={len(remote_assets)} topics={len(topics)} "
              f"draft={rel.get('isDraft')} prerelease={rel.get('isPrerelease')}")
    except Exception as exc:
        check("github_release_verification", False, f"{type(exc).__name__}: {exc}")

    # 4. GitHub Pages live validation.
    pages_info: dict = {}
    try:
        cp = run(["gh", "api", f"repos/{REPO_SLUG}/pages"])
        if cp.returncode != 0:
            raise RuntimeError(f"GitHub Pages not enabled: {cp.stderr[-300:]}")
        pages = json.loads(cp.stdout)
        base = (pages.get("html_url") or "").rstrip("/") + "/"
        source = pages.get("source", {})
        pages_info = {"url": base, "source": source, "status": pages.get("status")}
        check("github_pages_enabled_master_docs",
              pages.get("status") in ("built", "building", None) and source.get("branch") == "master"
              and source.get("path") in ("/docs", "docs") and base.startswith("https://"),
              f"url={base} source={source} status={pages.get('status')}")
        repo_cp = run(["gh", "api", f"repos/{REPO_SLUG}"])
        repo_meta = json.loads(repo_cp.stdout) if repo_cp.returncode == 0 else {}
        homepage = repo_meta.get("homepage") or ""
        description = repo_meta.get("description") or ""
        check("repo_homepage_description_updated",
              homepage.rstrip("/") == base.rstrip("/") and len(description) >= 30
              and "2.8.0" in description,
              f"homepage={homepage} descriptionLen={len(description)}")
        page_status: dict[str, dict] = {}
        link_cache: dict[str, int] = {}
        broken: list[str] = []
        all_pages_html: dict[str, str] = {}
        for page, markers in PAGES.items():
            url = urllib.parse.urljoin(base, page)
            status, body, ctype = http_get_retry(url)
            text = body.decode("utf-8", errors="replace")
            all_pages_html[page] = text
            ok = status == 200 and len(body) > 1000 and all(m in text for m in markers) \
                and '<html lang="en">' in text and "http://" not in text.replace("http://www.w3.org", "")
            page_status[page] = {"url": url, "status": status, "bytes": len(body), "ok": ok,
                                 "contentType": ctype}
            if not ok:
                broken.append(f"{page}: status={status} bytes={len(body)}")
            for attr in re.findall(r'(?:href|src)="([^"]+)"', text):
                if attr.startswith(("http://", "https://", "mailto:", "#")):
                    if "/releases/download/v2.7.0/" in attr:
                        broken.append(f"{page}: outdated release link {attr}")
                    run_match = re.search(r"/releases/download/v2\.8\.0/([^)#?]+)", attr)
                    if run_match and run_match.group(1) not in RELEASE_ASSETS:
                        broken.append(f"{page}: unknown release asset {attr}")
                    continue
                local = attr.split("#", 1)[0].split("?", 1)[0]
                if not local:
                    continue
                target = urllib.parse.urljoin(url, local)
                if target not in link_cache:
                    st, _, _ = http_get_retry(target, attempts=2)
                    link_cache[target] = st
                if link_cache[target] != 200:
                    broken.append(f"{page}: {local} -> {link_cache[target]}")
        for asset in sorted(EXPECTED_PAGE_ASSETS):
            url = urllib.parse.urljoin(base, asset)
            st, body, _ = http_get_retry(url)
            link_cache[url] = st
            if st != 200 or len(body) < 100:
                broken.append(f"asset {asset} -> {st}")
        download = all_pages_html.get("download.html", "")
        local_zip_hash = sha256(repo / "versions/2.8.0" / RELEASE_ASSETS[0])
        local_zip_size = (repo / "versions/2.8.0" / RELEASE_ASSETS[0]).stat().st_size
        checksum_ok = (f'id="package-sha256">{local_zip_hash}<' in download
                       and f'id="package-size">{local_zip_size}<' in download
                       and "DiscForge-CHD-2.8.0-corresponding-source.zip" in download)
        img_srcs = []
        for text in all_pages_html.values():
            for src in re.findall(r'<img[^>]+src="([^"]+)"', text):
                if src.startswith(("http://", "https://")):
                    broken.append(f"external image {src}")
                else:
                    img_srcs.append(src)
        allowed_imgs = {"assets/discforge-logo.png", "assets/screenshots/conversion.png",
                        "assets/screenshots/settings.png", "assets/screenshots/about.png"}
        images_ok = all(src in allowed_imgs for src in img_srcs) and len(set(img_srcs)) >= 1
        no_third_party_covers = images_ok and not any("external image" in b for b in broken)
        check("pages_six_live_pages_links_checksum",
              all(v["ok"] for v in page_status.values()) and not broken and checksum_ok
              and images_ok and no_third_party_covers
              and all(v["status"] == 200 for v in page_status.values()),
              f"pages={len(page_status)} linksChecked={len(link_cache)} broken={broken[:5]} "
              f"checksum={checksum_ok} images={images_ok} noThirdPartyCovers={no_third_party_covers}")
        # Headless live renders (non-intrusive background browser).
        shot_dir = evidence / "pages"
        shot_dir.mkdir(parents=True, exist_ok=True)
        headless: dict[str, dict] = {}
        work = Path(tempfile.mkdtemp(prefix="discforge-p21-edge-"))
        try:
            for page in PAGES:
                out = shot_dir / f"live-{page.replace('.html', '')}.png"
                ok, meta = edge_screenshot(urllib.parse.urljoin(base, page), out, work)
                headless[page] = {"ok": ok, **meta}
        finally:
            shutil.rmtree(work, ignore_errors=True)
        check("pages_live_headless_renders",
              len(headless) == 6 and all(v.get("ok") and v.get("bytes", 0) > 5000 for v in headless.values()),
              f"rendered={sum(1 for v in headless.values() if v.get('ok'))}/6")
        pages_info["pages"] = page_status
        pages_info["headless"] = headless
        pages_info["linksChecked"] = len(link_cache)
        pages_info["brokenLinks"] = broken[:20]
        pages_info["checksumMatchesPublishedZip"] = checksum_ok
    except Exception as exc:
        check("github_pages_live_validation", False, f"{type(exc).__name__}: {exc}")

    # 5. Production 2.8.0 installation, shortcut, user data and 2.7.0 preservation.
    production_info: dict = {}
    try:
        desktop = Path(os.environ.get("USERPROFILE", str(Path.home()))) / "Desktop"
        prod = repo / "versions/2.8.0/application"
        prod_snap = snapshot_tree(prod)
        package = verify_compliance.verify_package(prod, repo)
        with zipfile.ZipFile(published / RELEASE_ASSETS[0]) as zf:
            zip_files = {i.filename: i for i in zf.infolist() if not i.is_dir()}
            matches = set(zip_files) == set(prod_snap)
            for rel, info in zip_files.items():
                if not matches:
                    break
                h = hashlib.sha256()
                with zf.open(info) as handle:
                    for chunk in iter(lambda: handle.read(1 << 20), b""):
                        h.update(chunk)
                matches = (matches and info.file_size == prod_snap[rel]["size"]
                           and h.hexdigest() == prod_snap[rel]["sha256"])
        check("production_matches_published_zip",
              bool(prod_snap) and matches and package.get("files") == 576,
              f"files={len(prod_snap)} zipFiles={len(zip_files)} matches={matches}")
        prod_links = [p for p in desktop.iterdir() if p.is_file() and p.suffix.lower() == ".lnk"
                      and p.stem.lower() == "chdforge"]
        check("production_shortcut_present", len(prod_links) == 1,
              f"links={[p.name for p in prod_links]}")
        prod_meta_ok, prod_detail, prod_info = check_shortcut(
            desktop / "CHDForge.lnk", prod, "2.8.0", evidence, "production")
        check("production_shortcut_metadata_and_isolated_startup",
              prod_meta_ok and "rc=0" in prod_detail and "meta=True" in prod_detail
              and "version=Version=2.8.0" in prod_detail and "stage=Stage=" in prod_detail
              and "maximized=True" in prod_detail and "profiles6=True" in prod_detail
              and "isolatedPrefs=True" in prod_detail,
              prod_detail)
        prod27 = repo / "versions/2.7.0"
        snap27 = snapshot_tree(prod27)
        baseline = json.loads((repo / "versions/DEV/p101/production-2.7.0-baseline.json").read_text(encoding="utf-8"))
        base_files = baseline.get("files", {})
        baseline_ok = (len(snap27) == baseline.get("fileCount") == 571
                       and set(snap27) == set(base_files)
                       and all(snap27[rel]["size"] == base_files[rel]["size"]
                               and snap27[rel]["sha256"] == base_files[rel]["sha256"]
                               for rel in base_files))
        sha27_ok = False
        lines27 = [line.split() for line in (prod27 / "SHA256.txt").read_text(encoding="utf-8").splitlines()
                   if line.strip()]
        sha27_ok = bool(lines27) and all(
            len(parts) >= 2 and (prod27 / parts[-1].lstrip("*")).is_file()
            and sha256(prod27 / parts[-1].lstrip("*")) == parts[0].lower() for parts in lines27)
        check("production_2_7_0_preserved", baseline_ok and sha27_ok,
              f"files={len(snap27)} baseline={baseline.get('fileCount')} shaOk={sha27_ok}")
        install_record = json.loads((evidence / "production-install.json").read_text(encoding="utf-8"))
        check("production_user_data_preserved",
              install_record.get("passed") is True and install_record.get("userDataPreserved") is True
              and install_record.get("preferencesPreserved") is True
              and install_record.get("fromPublishedAsset") is True
              and install_record.get("zipSha256") == local_zip_hash,
              f"userData={install_record.get('userDataPreserved')} prefs={install_record.get('preferencesPreserved')}")
        production_info = {"path": str(prod), "files": len(prod_snap), "shortcut": prod_info,
                           "matchesPublishedZip": matches, "preserved270": baseline_ok}
    except Exception as exc:
        check("production_installation_validation", False, f"{type(exc).__name__}: {exc}")

    report = {
        "phase": "P2.1",
        "generatedAt": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
        "version": VERSION,
        "tag": TAG,
        "overall": "PASS" if not errors else "FAIL",
        "passed": not errors,
        "checkCount": len(checks),
        "failed": len(errors),
        "checks": checks,
        "release": release_info,
        "pages": pages_info,
        "production": production_info,
    }
    report_path = Path(args.report)
    report_path.parent.mkdir(parents=True, exist_ok=True)
    report_path.write_text(json.dumps(report, indent=2), encoding="utf-8")
    print(f"P2.1_RELEASE_VALIDATION={report['overall']} checks={len(checks)} failed={len(errors)} report={report_path}")
    for name, item in checks.items():
        print(f"  {'PASS' if item['ok'] else 'FAIL'} {name}: {item['detail']}")
    if errors:
        for err in errors:
            print(f"ERROR {err}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
