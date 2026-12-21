#!/usr/bin/env python3
"""Regenerate the tiny synthetic P1.1 LZMA2 fixtures (pattern bytes only, no game data).

Requires py7zr (test tooling only; NOT an application dependency):
    uv venv <temp-env> --python 3.12 && uv pip install --python <temp-env>/Scripts/python.exe py7zr
    <temp-env>/Scripts/python.exe BuildTools/Tests/gen_p11_fixtures.py

The pattern payload is deterministic; the permanent suite recomputes the expected
payload with pattern_bytes() and compares SHA-256 after extraction.
"""
from __future__ import annotations

import tempfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
OUT = HERE / "fixtures" / "p11"


def pattern_bytes(size: int, seed: int) -> bytes:
    block = bytes(((i >> 12) + seed * 31 + (i % 251)) & 0xFF for i in range(1 << 16))
    reps = size // len(block)
    return block * reps + block[: size % len(block)]


def main() -> int:
    import py7zr  # noqa: F401  (clear ImportError if tooling absent)

    OUT.mkdir(parents=True, exist_ok=True)
    jobs = [
        ("lzma2-dict32.7z", 32 * 1024 * 1024, pattern_bytes(8 * 1024 * 1024, 3)),
        ("lzma2-dict64-small.7z", 64 * 1024 * 1024, pattern_bytes(8 * 1024 * 1024, 3)),
        ("lzma2-dict128.7z", 128 * 1024 * 1024, pattern_bytes(72 * 1024 * 1024, 7)),
    ]
    with tempfile.TemporaryDirectory(prefix="discforge-p11-fixtures-") as tmp:
        src = Path(tmp)
        for name, dict_size, payload in jobs:
            raw = src / (name + ".bin")
            raw.write_bytes(payload)
            target = OUT / name
            with py7zr.SevenZipFile(target, "w",
                                    filters=[{"id": py7zr.FILTER_LZMA2, "dict_size": dict_size}]) as z:
                z.writeall(raw, "entry0.bin")
            print(name, target.stat().st_size, "dict", dict_size, "payload", len(payload))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
