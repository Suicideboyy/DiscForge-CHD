#!/usr/bin/env python3
"""Build the separate GPL/MAME corresponding-source archive for a release.

The end-user portable ZIP never contains this material. The archive carries the
exact MAME source snapshot, legacy wrapper source and reproducible build scripts
used for the bundled CHD binaries, together with license texts, notices,
checksums and build instructions. It is kept outside Git under versions/.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import os
import shutil
import sys
import tempfile
import time
import zipfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[1]
sys.path.insert(0, str(HERE))
import p101_common  # noqa: E402

MAME_ARCHIVE_NAME = "MAME-babdfe4c79c631064c0fa7c25fec135add75ad85.tar.gz"
MAME_ARCHIVE_SHA = "5426aca8d17ebf442e333496874df9cd628410b399ad9210a2b37f31d4bf05a4"
WRAPPER_SHA = "47de891fb3f413388f2a0f958071cb8f4cb5ad5e494e24e0375ac3376ddbf65a"


def sha256(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def app_version() -> str:
    import xml.etree.ElementTree as ET
    root = ET.parse(REPO / "Directory.Build.props").getroot()
    value = root.findtext("./PropertyGroup/DiscForgeVersion")
    if not value:
        raise RuntimeError("DiscForgeVersion missing in Directory.Build.props")
    return value.strip()


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--version", default=app_version())
    parser.add_argument("--bundle", default=os.environ.get("CHDOPT_SOURCE_BUNDLE")
                        or str(REPO / "versions/DEV/redistribution/source-bundle"))
    parser.add_argument("--output", default="")
    args = parser.parse_args()
    version = args.version
    bundle = Path(args.bundle).resolve()
    output = Path(args.output).resolve() if args.output else (
        REPO / "versions" / version / f"DiscForge-CHD-{version}-corresponding-source.zip")
    if not bundle.is_dir():
        print(f"source bundle missing: {bundle}. Supply --bundle or CHDOPT_SOURCE_BUNDLE "
              "with the maintainer-local MAME/wrapper source bundle prepared for the release.",
              file=sys.stderr)
        return 2
    if sha256(bundle / "wrapper/main.cpp") != WRAPPER_SHA:
        print("wrapper source hash mismatch", file=sys.stderr)
        return 1
    archive = bundle / "sources" / MAME_ARCHIVE_NAME
    if not archive.is_file() or sha256(archive) != MAME_ARCHIVE_SHA:
        print("MAME source archive missing or hash mismatch", file=sys.stderr)
        return 1
    output.parent.mkdir(parents=True, exist_ok=True)
    prefix = f"DiscForge-CHD-{version}-corresponding-source"
    tmp = Path(tempfile.mkdtemp(prefix="discforge-corresponding-"))
    work = tmp / prefix
    try:
        shutil.copytree(bundle, work)
        # Refresh all repository-owned compliance materials so the published
        # archive always carries the exact current sources, build scripts,
        # license texts and notices (no stale bundle copies).
        shutil.copy2(REPO / "BuildTools/ChdMan/README.md", work / "chdman/README.md")
        shutil.copy2(REPO / "BuildTools/ChdMan/build.ps1", work / "chdman/build.ps1")
        shutil.copy2(REPO / "BuildTools/ChdMan/build-chdman.sh", work / "chdman/build-chdman.sh")
        shutil.copy2(REPO / "BuildTools/ChdV4/main.cpp", work / "wrapper/main.cpp")
        shutil.copy2(REPO / "BuildTools/ChdV4/README.md", work / "wrapper/README.md")
        shutil.copy2(REPO / "BuildTools/ChdV4/build.ps1", work / "wrapper/build.ps1")
        shutil.copy2(REPO / "BuildTools/ChdV4/benchmark_wrapper.py",
                     work / "wrapper/benchmark_wrapper.py")
        (work / "sources/SHA256.txt").write_text(
            f"{MAME_ARCHIVE_SHA}  {MAME_ARCHIVE_NAME}\n", encoding="utf-8")
        licenses = work / "licenses"
        if licenses.exists():
            shutil.rmtree(licenses)
        licenses.mkdir(parents=True, exist_ok=True)
        for p in sorted((REPO / "fontes/licenses").iterdir()):
            if p.is_file():
                shutil.copy2(p, licenses / p.name)
        notices = work / "notices"
        if notices.exists():
            shutil.rmtree(notices)
        notices.mkdir(parents=True, exist_ok=True)
        shutil.copy2(REPO / "THIRD-PARTY.md", notices / "THIRD-PARTY.en.md")
        shutil.copy2(REPO / "docs/pt-BR/THIRD-PARTY.md", notices / "THIRD-PARTY.pt-BR.md")
        asset = output.name
        (work / "README.md").write_text(
            f"# DiscForge CHD {version} — CHD tool corresponding source\n\n"
            f"This archive accompanies the DiscForge CHD {version} Windows x64 portable release\n"
            f"as the separate corresponding source for the bundled CHD binaries.\n\n"
            "It is not included in the end-user portable ZIP. No game images, cover art,\n"
            "user preferences or application binaries are present here.\n\n"
            "## Contents\n\n"
            "- `chdman/` — reproducible official MAME chdman build scripts, flags and README\n"
            "  for the AMD Zen 3 and generic x64 variants (MAME 0.289,\n"
            "  commit `babdfe4c79c631064c0fa7c25fec135add75ad85`).\n"
            "- `wrapper/` — DiscForge CHD v4 wrapper source (`main.cpp`, SPDX BSD-3-Clause),\n"
            "  build script and validation helper.\n"
            f"- `sources/{MAME_ARCHIVE_NAME}` — unmodified official MAME source\n"
            f"  archive, SHA-256 `{MAME_ARCHIVE_SHA}`.\n"
            "- `licenses/` — MAME/third-party license texts, notices, `COMPONENTS.json`\n"
            "  and CycloneDX `SBOM.json`.\n"
            "- `notices/` — English and Brazilian Portuguese third-party notices.\n"
            "- `SOURCE-OFFER.md` — source availability and build instructions.\n"
            "- `SHA256SUMS.txt` — SHA-256 checksums for every other file in this archive.\n\n"
            "The end-user release asset is `DiscForge-CHD-" + version + "-win-x64.zip` and the\n"
            "application source archive is `DiscForge-CHD-" + version + "-source.zip`.\n",
            encoding="utf-8")
        (work / "SOURCE-OFFER.md").write_text(
            f"# DiscForge CHD {version} — corresponding source offer and build instructions\n\n"
            f"Release asset: `{asset}` (published alongside DiscForge CHD {version} on\n"
            f"<https://github.com/Suicideboyy/DiscForge-CHD/releases/tag/v{version}>).\n"
            "The portable application ZIP does not contain this archive.\n\n"
            "## Bundled binaries and exact source\n\n"
            "- `chdman-amd-zen3.exe` — SHA-256\n"
            "  `a0ad59cbd71828af97172c0779a37a15166f80e0a8d5c0bb1b7d33be93786122`\n"
            "  (3,136,512 bytes), MAME `babdfe4c79c631064c0fa7c25fec135add75ad85`,\n"
            "  `ARCHOPTS=\"-march=znver3 -mtune=znver3\"`.\n"
            "- `chdman-x64.exe` — SHA-256\n"
            "  `284a40208b1f46f5b25d963d5119bb051848baa803aa95fc678e9ec5d2b4dc54`\n"
            "  (2,845,184 bytes), same MAME commit with\n"
            "  `ARCHOPTS=\"-march=x86-64 -mtune=generic\"`.\n"
            "- `chd-v4.exe` — SHA-256\n"
            "  `8e11a69929a8e833f632d1959b1aae1d2cfcc1d9c4c181473bfd7f2ede6458b0`\n"
            "  (4,702,834 bytes), built from `wrapper/main.cpp` (SHA-256\n"
            f"  `{WRAPPER_SHA}`) linked against static MAME `babdfe4` libraries.\n\n"
            "## Reproducible build instructions\n\n"
            "- MAME chdman: see `chdman/README.md`, `chdman/build-chdman.sh` and\n"
            "  `chdman/build.ps1` (isolated MSYS2 UCRT64, GCC 16.2.0-7; extract\n"
            f"  `sources/{MAME_ARCHIVE_NAME}` to two independent directories for the\n"
            "  AMD Zen 3 and generic x64 profiles; no MAME source patches).\n"
            "- Legacy CHD v4 wrapper: see `wrapper/README.md` and `wrapper/build.ps1`.\n"
            "  Extract the same MAME source, build static libraries, then compile\n"
            "  `wrapper/main.cpp` with the recorded flags and MAME static libraries.\n\n"
            "## License notices\n\n"
            "MAME is distributed under GPL-2.0 as a whole; individual files may carry\n"
            "other licenses noted in their headers. License texts are included under\n"
            "`licenses/`. The wrapper declares BSD-3-Clause but links MAME and other\n"
            "GPL/third-party libraries, so the combined binary is subject to the\n"
            "applicable obligations.\n\n"
            "## Compliance\n\n"
            "Compliance for this release is verified against concrete requirements:\n"
            "matching pinned binary, wrapper and upstream MAME source hashes, license\n"
            "texts and notices included here and in the portable package, reproducible\n"
            "build scripts/flags, and this corresponding-source archive published as a\n"
            "separate asset alongside the release. Component updates require only\n"
            "incremental review of changed files, licenses and notices; publication\n"
            "blocks only for a concrete missing or mismatched mandatory material.\n"
            "See `THIRD-PARTY.md` and `licenses/COMPONENTS.json`.\n",
            encoding="utf-8")
        sums = []
        for p in sorted(work.rglob("*")):
            if p.is_file() and p.name != "SHA256SUMS.txt":
                sums.append(f"{sha256(p)}  {p.relative_to(work).as_posix()}")
        (work / "SHA256SUMS.txt").write_text("\n".join(sums) + "\n", encoding="utf-8")
        candidate = output.with_name(output.name + ".tmp")
        try:
            fixed = (2026, 12, 20, 0, 0, 0)
            with zipfile.ZipFile(candidate, "w", zipfile.ZIP_DEFLATED, compresslevel=6) as zf:
                for p in sorted(work.rglob("*")):
                    if not p.is_file():
                        continue
                    rel = f"{prefix}/{p.relative_to(work).as_posix()}"
                    info = zipfile.ZipInfo(rel, date_time=fixed)
                    info.compress_type = zipfile.ZIP_STORED if p.suffixes[-2:] == [".tar", ".gz"] else zipfile.ZIP_DEFLATED
                    info.external_attr = (0o644 & 0xFFFF) << 16
                    with p.open("rb") as src, zf.open(info, "w") as dst:
                        shutil.copyfileobj(src, dst, 1 << 20)
            os.replace(candidate, output)
        finally:
            if candidate.exists():
                candidate.unlink()
        manifest = {
            "generatedAt": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
            "version": version,
            "asset": output.name,
            "sha256": sha256(output),
            "bytes": output.stat().st_size,
            "sourceFingerprint": p101_common.source_fingerprint(REPO),
            "includedFiles": len(sums) + 1,
            "mameArchiveSha256": MAME_ARCHIVE_SHA,
            "wrapperSourceSha256": WRAPPER_SHA,
        }
        print(json.dumps(manifest, indent=2))
        return 0
    finally:
        shutil.rmtree(tmp, ignore_errors=True)


if __name__ == "__main__":
    raise SystemExit(main())
