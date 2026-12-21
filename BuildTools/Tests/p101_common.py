#!/usr/bin/env python3
"""Shared fingerprint/checksum helpers for P1.0.1 evidence and the DEV gate."""
from __future__ import annotations

import hashlib
from pathlib import Path

REPO = Path(__file__).resolve().parents[2]

EVIDENCE_INPUTS = [
    "global.json",
    "fontes/tools/chdman-x64.exe",
    "fontes/tools/chd-v4.exe",
    "BuildTools/Tests/p101_fixtures.py",
    "BuildTools/Tests/bench_profiles.py",
    "BuildTools/Tests/bench_profiles_representative.py",
    "BuildTools/Tests/run_real_conversion_ui.py",
    "BuildTools/Tests/p101_common.py",
]


def sha256_file(path: Path) -> str:
    h = hashlib.sha256()
    with Path(path).open("rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def source_fingerprint(repo: Path = REPO) -> str:
    """Hash app source/assets + pinned tools + benchmark/evidence harness."""
    repo = Path(repo)
    files: list[Path] = []
    fontes = repo / "fontes"
    for p in fontes.rglob("*"):
        if not p.is_file():
            continue
        rel = p.relative_to(fontes)
        if any(part in ("bin", "obj", "tools") for part in rel.parts):
            continue
        files.append(p)
    for rel in EVIDENCE_INPUTS:
        p = repo / rel
        if p.is_file():
            files.append(p)
    unique = {p.relative_to(repo).as_posix(): p for p in files}
    h = hashlib.sha256()
    for rel in sorted(unique):
        h.update(rel.encode("utf-8"))
        h.update(b"\0")
        h.update(sha256_file(unique[rel]).encode("ascii"))
        h.update(b"\n")
    return h.hexdigest()
