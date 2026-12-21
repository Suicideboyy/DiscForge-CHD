#!/usr/bin/env python3
"""Objective compliance verification for DiscForge CHD release materials.

P2.1 policy: verify concrete mandatory materials instead of generic approval
wording: pinned binary/source hashes, complete license texts/notices, clean
portable package, separate corresponding-source archive and release checksums.
DEV builds/tests do not require publication checks; publication fails only when
a required material is missing or mismatched.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import re
import sys
import zipfile
from pathlib import Path
from typing import Any

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[1]

MAME_COMMIT = "babdfe4c79c631064c0fa7c25fec135add75ad85"
MAME_ARCHIVE_NAME = f"MAME-{MAME_COMMIT}.tar.gz"
MAME_ARCHIVE_SHA256 = "5426aca8d17ebf442e333496874df9cd628410b399ad9210a2b37f31d4bf05a4"
WRAPPER_SOURCE_SHA256 = "47de891fb3f413388f2a0f958071cb8f4cb5ad5e494e24e0375ac3376ddbf65a"
COPYING_BABDFE4_SHA256 = "8a103e3ed5855346a1c52dbc6efd1d30bc801a2dfe4f7ab1e1f2d417c43ee440"

BINARIES = {
    "fontes/tools/chdman-amd-zen3.exe": (
        "a0ad59cbd71828af97172c0779a37a15166f80e0a8d5c0bb1b7d33be93786122", 3136512),
    "fontes/tools/chdman-x64.exe": (
        "284a40208b1f46f5b25d963d5119bb051848baa803aa95fc678e9ec5d2b4dc54", 2845184),
    "fontes/tools/chd-v4.exe": (
        "8e11a69929a8e833f632d1959b1aae1d2cfcc1d9c4c181473bfd7f2ede6458b0", 4702834),
}
COMPONENT_IDS = {
    "fontes/tools/chdman-amd-zen3.exe": "mame-chdman-amd-zen3",
    "fontes/tools/chdman-x64.exe": "mame-chdman-x64",
    "fontes/tools/chd-v4.exe": "chd-v4-wrapper",
}

# Every file shipped in fontes/licenses must be automatically included in the
# portable package's licenses/ directory.
REQUIRED_LICENSES = (
    "COMPONENTS.json",
    "SBOM.json",
    "MAME-NOTICE.txt",
    "MAME-COPYING-babdfe4.txt",
    "MAME-COPYING-a5da980.txt",
    "MAME-COPYING-mame0289.txt",
    "MAME-GPL-2.0.txt",
    "MAME-LGPL-2.1.txt",
    "MAME-BSD-2-Clause.txt",
    "MAME-BSD-3-Clause.txt",
    "MAME-BSL-1.0.txt",
    "MAME-CC0.txt",
    "MAME-MIT.txt",
    "MAME-Zlib.txt",
    "SharpCompress-LICENSE.txt",
)

REQUIRED_PACKAGE_FILES = (
    "DiscForge-CHD.exe",
    "app/DiscForge-CHD.dll",
    "app/DiscForge.Launcher.dll",
    "app/DiscForge-CHD.runtimeconfig.json",
    "documentation/THIRD-PARTY.md",
    "documentation/pt-BR/THIRD-PARTY.md",
    "USER-GUIDE.txt",
)

RUNTIME_LICENSE_PATTERNS = (
    ("dotnet runtime license", re.compile(r"^dotnet-license", re.I)),
    ("Windows App SDK license", re.compile(r"WindowsAppSDK.*license", re.I)),
    ("WebView2 SDK license", re.compile(r"WebView2.*license", re.I)),
    ("SharpCompress license", re.compile(r"^SharpCompress-license", re.I)),
)

FORBIDDEN_SUFFIXES = (".iso", ".chd", ".cue", ".bin", ".toc", ".ccd", ".mds", ".gdi")


class ComplianceError(RuntimeError):
    pass


def require(condition: bool, message: str) -> None:
    if not condition:
        raise ComplianceError(message)


def sha256_file(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as handle:
        for chunk in iter(lambda: handle.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def sha256_stream(handle) -> str:
    h = hashlib.sha256()
    for chunk in iter(lambda: handle.read(1 << 20), b""):
        h.update(chunk)
    return h.hexdigest()


def _safe_member(name: str, context: str) -> str:
    normalized = name.replace("\\", "/")
    require(not normalized.startswith("/") and ":" not in normalized.split("/")[0],
            f"{context}: absolute archive member {name}")
    parts = normalized.split("/")
    require(".." not in parts, f"{context}: path traversal member {name}")
    return normalized


def _forbidden_name(name: str) -> bool:
    low = name.lower().rstrip("/")
    leaf = low.rsplit("/", 1)[-1]
    if leaf in ("preferences.json", "analysis-index.json"):
        return True
    if leaf.endswith(FORBIDDEN_SUFFIXES):
        return True
    if "source-bundle" in low or "corresponding-source" in low:
        return True
    return False


def _check_license_bytes(label: str, name: str, data: bytes) -> None:
    require(len(data) > 0, f"{label}: license material empty: {name}")
    if name == "MAME-COPYING-babdfe4.txt":
        require(hashlib.sha256(data).hexdigest() == COPYING_BABDFE4_SHA256,
                f"{label}: MAME-COPYING-babdfe4.txt hash mismatch")


def verify_repo(repo: Path = REPO, require_bundle: bool = False) -> dict[str, Any]:
    repo = repo.resolve()
    comp = json.loads((repo / "fontes/licenses/COMPONENTS.json").read_text(encoding="utf-8"))
    require(comp.get("complianceStatus") == "cleared",
            f"COMPONENTS.json complianceStatus is {comp.get('complianceStatus')!r}, expected 'cleared'")
    notice = str(comp.get("complianceNotice", ""))
    require("open-blocked" not in notice.lower(), "COMPONENTS.json notice still contains open-blocked")
    require(all(term in notice.lower() for term in ("verified", "corresponding source", "license")),
            "COMPONENTS.json notice lacks objective verification/corresponding-source/license wording")
    by_id = {c.get("id"): c for c in comp.get("components", [])}
    for rel, (expected_hash, expected_size) in BINARIES.items():
        cid = COMPONENT_IDS[rel]
        path = repo / rel
        require(path.is_file(), f"missing binary {rel}")
        require(path.stat().st_size == expected_size, f"binary size mismatch {rel}")
        require(sha256_file(path) == expected_hash, f"binary hash mismatch {rel}")
        c = by_id.get(cid)
        require(c is not None, f"COMPONENTS.json missing component {cid}")
        require(c.get("file") == rel, f"COMPONENTS.json file mismatch for {cid}")
        require(c.get("sha256") == expected_hash and c.get("bytes") == expected_size,
                f"COMPONENTS.json pinned hash/size mismatch for {cid}")
        require(c.get("sourceCommit") == MAME_COMMIT, f"component commit mismatch for {cid}")
        require(c.get("patches") == [], f"component {cid} lists undocumented patches")
    wrapper = by_id.get("chd-v4-wrapper", {})
    require(wrapper.get("sourceSha256") == WRAPPER_SOURCE_SHA256,
            "wrapper source hash stale in COMPONENTS.json")
    wrapper_src = repo / "BuildTools/ChdV4/main.cpp"
    require(wrapper_src.is_file() and sha256_file(wrapper_src) == WRAPPER_SOURCE_SHA256,
            "wrapper source hash mismatch")

    sbom_raw = (repo / "fontes/licenses/SBOM.json").read_text(encoding="utf-8")
    require("open-blocked" not in sbom_raw.lower(), "SBOM still contains open-blocked")
    sbom = json.loads(sbom_raw)
    require(sbom.get("bomFormat") == "CycloneDX", "SBOM is not CycloneDX")
    props = {p.get("name"): p.get("value") for p in sbom.get("metadata", {}).get("properties", [])}
    require(props.get("discforge:complianceStatus") == "cleared",
            "SBOM discforge:complianceStatus is not cleared")
    sbom_hash_map = {}
    for c in sbom.get("components", []):
        for h in c.get("hashes", []):
            if h.get("alg") == "SHA-256":
                sbom_hash_map[h.get("content")] = c.get("name")
    for rel, (expected_hash, _) in BINARIES.items():
        require(expected_hash in sbom_hash_map, f"SBOM missing pinned hash for {rel}")

    license_dir = repo / "fontes/licenses"
    licenses: dict[str, dict[str, Any]] = {}
    unexpected = sorted(
        p.name for p in license_dir.iterdir()
        if p.name not in REQUIRED_LICENSES or not p.is_file()
    )
    require(not unexpected,
            f"unexpected/unapproved entries in fontes/licenses: {unexpected}")
    for name in REQUIRED_LICENSES:
        path = license_dir / name
        require(path.is_file(), f"missing required license material fontes/licenses/{name}")
        data = path.read_bytes()
        _check_license_bytes("repo", name, data)
        licenses[name] = {"bytes": len(data), "sha256": hashlib.sha256(data).hexdigest()}
    for name in sorted(licenses):
        require(not _forbidden_name(name), f"unexpected forbidden file in licenses: {name}")
    mame_notice = (license_dir / "MAME-NOTICE.txt").read_text(encoding="utf-8")
    require("open-blocked" not in mame_notice.lower(), "MAME-NOTICE.txt still contains open-blocked")
    require("corresponding-source" in mame_notice and MAME_COMMIT in mame_notice,
            "MAME-NOTICE.txt lacks corresponding-source/commit details")
    for rel in ("THIRD-PARTY.md", "docs/pt-BR/THIRD-PARTY.md",
                "BuildTools/ChdMan/README.md", "BuildTools/ChdV4/README.md"):
        text = (repo / rel).read_text(encoding="utf-8")
        require("open-blocked" not in text.lower(), f"{rel} still contains open-blocked")
        if rel.endswith("README.md"):
            require(len(text) > 200, f"{rel} missing provenance content")
        else:
            require("corresponding-source" in text and MAME_COMMIT in text,
                    f"{rel} lacks corresponding-source/commit details")

    agents = (repo / "AGENTS.md").read_text(encoding="utf-8")
    policy_markers = (
        "Compliance and publication policy",
        "DEV builds and local validation do not depend on publication gates",
        "Components previously verified do not require a new audit",
        "Publication is blocked only for a concrete non-compliance",
    )
    for marker in policy_markers:
        require(marker.lower() in agents.lower(),
                f"AGENTS.md missing permanent policy: {marker}")

    bundle_path = repo / "versions/DEV/redistribution/source-bundle"
    bundle_summary: dict[str, Any] = {"checked": False}
    if require_bundle:
        require(bundle_path.is_dir(), f"maintainer source bundle missing: {bundle_path}")
    if bundle_path.is_dir():
        wrapper_bundle = bundle_path / "wrapper/main.cpp"
        archive = bundle_path / "sources" / MAME_ARCHIVE_NAME
        require(wrapper_bundle.is_file() and sha256_file(wrapper_bundle) == WRAPPER_SOURCE_SHA256,
                "source bundle wrapper source hash mismatch")
        require(archive.is_file() and sha256_file(archive) == MAME_ARCHIVE_SHA256,
                "source bundle MAME archive hash mismatch")
        for rel in ("chdman/build.ps1", "chdman/build-chdman.sh", "chdman/README.md",
                    "wrapper/build.ps1", "wrapper/README.md", "licenses/COMPONENTS.json"):
            path = bundle_path / rel
            require(path.is_file() and path.stat().st_size > 0,
                    f"source bundle missing required material {rel}")
        bundle_summary = {"checked": True, "bytes": archive.stat().st_size,
                          "mameArchiveSha256": MAME_ARCHIVE_SHA256}

    return {
        "passed": True,
        "mode": "repo",
        "complianceStatus": "cleared",
        "version": _app_version(repo),
        "components": len(BINARIES),
        "licenses": len(licenses),
        "licenseBytes": sum(v["bytes"] for v in licenses.values()),
        "sourceBundle": bundle_summary,
    }


def _app_version(repo: Path) -> str:
    import xml.etree.ElementTree as ET
    root = ET.parse(repo / "Directory.Build.props").getroot()
    value = root.findtext("./PropertyGroup/DiscForgeVersion")
    require(bool(value), "Directory.Build.props missing DiscForgeVersion")
    return value.strip()


def verify_package(app: Path, repo: Path = REPO) -> dict[str, Any]:
    app = app.resolve()
    repo = repo.resolve()
    require(app.is_dir(), f"package directory missing: {app}")
    for rel in REQUIRED_PACKAGE_FILES:
        path = app / rel
        require(path.is_file() and path.stat().st_size > 0, f"package missing required file: {rel}")
    licenses_dir = app / "licenses"
    require(licenses_dir.is_dir(), "package missing licenses/ directory")
    license_stats: dict[str, Any] = {}
    for name in REQUIRED_LICENSES:
        path = licenses_dir / name
        require(path.is_file(), f"package missing licenses/{name}")
        data = path.read_bytes()
        _check_license_bytes("package", name, data)
        src = repo / "fontes/licenses" / name
        if src.is_file():
            require(hashlib.sha256(data).hexdigest() == sha256_file(src),
                    f"package licenses/{name} differs from fontes/licenses/{name}")
        license_stats[name] = len(data)
    names = [p.name for p in licenses_dir.iterdir() if p.is_file()]
    for label, rx in RUNTIME_LICENSE_PATTERNS:
        require(any(rx.search(name) for name in names),
                f"package missing required runtime license material: {label}")
    comp = json.loads((licenses_dir / "COMPONENTS.json").read_text(encoding="utf-8"))
    require(comp.get("complianceStatus") == "cleared", "package COMPONENTS.json is not cleared")
    sbom = json.loads((licenses_dir / "SBOM.json").read_text(encoding="utf-8"))
    props = {p.get("name"): p.get("value") for p in sbom.get("metadata", {}).get("properties", [])}
    require(props.get("discforge:complianceStatus") == "cleared",
            "package SBOM compliance status is not cleared")
    files = [p for p in app.rglob("*") if p.is_file()]
    for p in files:
        rel = p.relative_to(app).as_posix()
        require(not _forbidden_name(rel), f"package contains forbidden/private file: {rel}")
    return {
        "passed": True,
        "mode": "package",
        "path": str(app),
        "files": len(files),
        "bytes": sum(p.stat().st_size for p in files),
        "licenses": len(license_stats),
    }


def verify_corresponding(archive: Path, version: str = "") -> dict[str, Any]:
    archive = archive.resolve()
    require(archive.is_file() and archive.stat().st_size > 0, f"corresponding-source missing: {archive}")
    version = version or _app_version(REPO)
    prefix = f"DiscForge-CHD-{version}-corresponding-source/"
    required_tail = (
        "README.md",
        "SOURCE-OFFER.md",
        "SHA256SUMS.txt",
        "sources/SHA256.txt",
        f"sources/{MAME_ARCHIVE_NAME}",
        "notices/THIRD-PARTY.en.md",
        "notices/THIRD-PARTY.pt-BR.md",
        "chdman/README.md",
        "chdman/build.ps1",
        "chdman/build-chdman.sh",
        "wrapper/main.cpp",
        "wrapper/README.md",
        "wrapper/build.ps1",
    ) + tuple(f"licenses/{name}" for name in REQUIRED_LICENSES)
    files: dict[str, zipfile.ZipInfo] = {}
    with zipfile.ZipFile(archive) as zf:
        infos = [i for i in zf.infolist() if not i.is_dir()]
        require(bool(infos), "corresponding-source archive is empty")
        for info in infos:
            name = _safe_member(info.filename, "corresponding-source")
            require(name.startswith(prefix), f"unexpected root member: {name}")
            require(not _forbidden_name(name[len(prefix):]),
                    f"forbidden material in corresponding source: {name}")
            files[name[len(prefix):]] = info
        for tail in required_tail:
            require(tail in files, f"corresponding-source missing {tail}")
        for name in REQUIRED_LICENSES:
            info = files[f"licenses/{name}"]
            data = zf.read(info)
            _check_license_bytes("corresponding-source", name, data)
            src = REPO / "fontes/licenses" / name
            if src.is_file():
                require(hashlib.sha256(data).hexdigest() == sha256_file(src),
                        f"corresponding-source licenses/{name} differs from repository")
        wrapper = zf.read(files["wrapper/main.cpp"])
        require(hashlib.sha256(wrapper).hexdigest() == WRAPPER_SOURCE_SHA256,
                "corresponding-source wrapper/main.cpp hash mismatch")
        with zf.open(files[f"sources/{MAME_ARCHIVE_NAME}"]) as handle:
            require(sha256_stream(handle) == MAME_ARCHIVE_SHA256,
                    "corresponding-source MAME archive hash mismatch")
        sums_text = zf.read(files["SHA256SUMS.txt"]).decode("utf-8")
        sums: dict[str, str] = {}
        for line in sums_text.splitlines():
            if not line.strip():
                continue
            m = re.match(r"^([0-9a-f]{64})  (.+)$", line)
            require(bool(m), f"invalid SHA256SUMS line: {line[:80]}")
            sums[m.group(2)] = m.group(1)
        expected_files = set(files) - {"SHA256SUMS.txt"}
        require(set(sums) == expected_files,
                "SHA256SUMS.txt entries do not match corresponding-source contents")
        for rel, expected in sums.items():
            with zf.open(files[rel]) as handle:
                require(sha256_stream(handle) == expected,
                        f"corresponding-source checksum mismatch: {rel}")
        offer = zf.read(files["SOURCE-OFFER.md"]).decode("utf-8")
        for token in (MAME_COMMIT, *[h for h, _ in BINARIES.values()], "build"):
            require(token in offer, f"SOURCE-OFFER.md missing {token}")
        for rel in ("README.md", "SOURCE-OFFER.md", "chdman/README.md", "wrapper/README.md",
                    "notices/THIRD-PARTY.en.md", "notices/THIRD-PARTY.pt-BR.md"):
            text = zf.read(files[rel]).decode("utf-8")
            require("open-blocked" not in text.lower(),
                    f"corresponding-source {rel} still contains open-blocked")
    return {
        "passed": True,
        "mode": "corresponding",
        "asset": archive.name,
        "bytes": archive.stat().st_size,
        "sha256": sha256_file(archive),
        "files": len(files),
    }


def _parse_manifest(path: Path) -> dict[str, tuple[str, int]]:
    entries: dict[str, tuple[str, int]] = {}
    for line in path.read_text(encoding="utf-8").splitlines():
        if not line.strip():
            continue
        m = re.match(r"^([0-9a-f]{64})\s+(\d+)\s+(.+)$", line)
        require(bool(m), f"invalid manifest line: {line[:100]}")
        rel = _safe_member(m.group(3).strip(), "manifest")
        entries[rel] = (m.group(1), int(m.group(2)))
    return entries


def verify_package_zip(zip_path: Path, manifest_path: Path, version: str) -> dict[str, Any]:
    require(zip_path.is_file(), f"portable ZIP missing: {zip_path.name}")
    require(manifest_path.is_file(), f"package manifest missing: {manifest_path.name}")
    manifest = _parse_manifest(manifest_path)
    with zipfile.ZipFile(zip_path) as zf:
        infos = [i for i in zf.infolist() if not i.is_dir()]
        require(bool(infos), "portable ZIP is empty")
        seen: set[str] = set()
        total = 0
        for info in infos:
            name = _safe_member(info.filename, "portable ZIP")
            require(name not in seen, f"duplicate ZIP member: {name}")
            seen.add(name)
            require(name in manifest, f"portable ZIP member not in manifest: {name}")
            require(not _forbidden_name(name), f"portable ZIP contains forbidden file: {name}")
            expected_hash, expected_size = manifest[name]
            require(info.file_size == expected_size, f"portable ZIP size mismatch: {name}")
            with zf.open(info) as handle:
                actual = sha256_stream(handle)
            require(actual == expected_hash, f"portable ZIP hash mismatch: {name}")
            total += info.file_size
        require(set(manifest) == seen, "package manifest lists files absent from portable ZIP")
        for rel in REQUIRED_PACKAGE_FILES:
            require(rel in seen, f"portable ZIP missing {rel}")
        for name in REQUIRED_LICENSES:
            rel = f"licenses/{name}"
            require(rel in seen, f"portable ZIP missing licenses/{name}")
        license_names = [n[len("licenses/"):] for n in seen if n.startswith("licenses/")]
        for label, rx in RUNTIME_LICENSE_PATTERNS:
            require(any(rx.search(n) for n in license_names),
                    f"portable ZIP missing runtime license: {label}")
        comp = json.loads(zf.read("licenses/COMPONENTS.json").decode("utf-8"))
        require(comp.get("complianceStatus") == "cleared", "portable ZIP COMPONENTS.json is not cleared")
    return {"files": len(seen), "bytes": total}


def verify_release(folder: Path, version: str = "") -> dict[str, Any]:
    folder = folder.resolve()
    version = version or _app_version(REPO)
    package = folder / f"DiscForge-CHD-{version}-win-x64.zip"
    manifest = folder / f"DiscForge-CHD-{version}-manifest.txt"
    sources = folder / f"DiscForge-CHD-{version}-source.zip"
    corresponding = folder / f"DiscForge-CHD-{version}-corresponding-source.zip"
    sha_file = folder / "SHA256.txt"
    for path in (package, manifest, sources, corresponding, sha_file):
        require(path.is_file(), f"release asset missing: {path.name}")
    checksums: dict[str, str] = {}
    for line in sha_file.read_text(encoding="utf-8").splitlines():
        if not line.strip():
            continue
        m = re.match(r"^([0-9a-fA-F]{64})  (\S+)$", line)
        require(bool(m), f"invalid SHA256.txt line: {line[:80]}")
        checksums[m.group(2)] = m.group(1).lower()
    expected_assets = {package.name, manifest.name, sources.name, corresponding.name}
    require(set(checksums) == expected_assets,
            f"SHA256.txt assets mismatch: {sorted(checksums)}")
    assets: dict[str, Any] = {}
    for name in sorted(expected_assets):
        path = folder / name
        actual = sha256_file(path)
        require(actual == checksums[name], f"SHA256.txt mismatch for {name}")
        assets[name] = {"bytes": path.stat().st_size, "sha256": actual}
    package_info = verify_package_zip(package, manifest, version)
    corresponding_info = verify_corresponding(corresponding, version)
    with zipfile.ZipFile(sources) as zf:
        source_names = {i.filename for i in zf.infolist() if not i.is_dir()}
        for required in ("README.md", "THIRD-PARTY.md", "RELEASE.md", "SOURCE.md"):
            require(required in source_names, f"source archive missing {required}")
        require(any(n.startswith("fontes/") for n in source_names), "source archive missing fontes/")
        require(any(n.startswith("BuildTools/") for n in source_names), "source archive missing BuildTools/")
        require(not any(_forbidden_name(n) for n in source_names),
                "source archive contains forbidden local material")
    return {
        "passed": True,
        "mode": "release",
        "version": version,
        "assetCount": len(assets),
        "assets": assets,
        "package": package_info,
        "corresponding": corresponding_info,
    }


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mode", choices=["repo", "package", "corresponding", "release"])
    parser.add_argument("--repo-root", default=str(REPO))
    parser.add_argument("--app", default="")
    parser.add_argument("--archive", default="")
    parser.add_argument("--folder", default="")
    parser.add_argument("--version", default="")
    parser.add_argument("--require-bundle", action="store_true")
    args = parser.parse_args()
    try:
        if args.mode == "repo":
            result = verify_repo(Path(args.repo_root), require_bundle=args.require_bundle)
        elif args.mode == "package":
            require(bool(args.app), "--app is required for package verification")
            result = verify_package(Path(args.app), Path(args.repo_root))
        elif args.mode == "corresponding":
            require(bool(args.archive), "--archive is required for corresponding verification")
            result = verify_corresponding(Path(args.archive), args.version)
        else:
            require(bool(args.folder), "--folder is required for release verification")
            result = verify_release(Path(args.folder), args.version)
    except (ComplianceError, OSError, zipfile.BadZipFile, json.JSONDecodeError, KeyError) as exc:
        print(f"COMPLIANCE_FAIL {args.mode}: {exc}", file=sys.stderr)
        return 1
    print(json.dumps(result, indent=2))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
