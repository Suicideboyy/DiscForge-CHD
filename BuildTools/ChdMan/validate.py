#!/usr/bin/env python3
"""Functional validation for DiscForge CHD chdman candidate builds.

Generates synthetic, redistributable CD/DVD fixtures only. Does not use game
images. Tests both new binaries independently and cross-checks their CHDs.
"""
from __future__ import annotations

import argparse
import ctypes
import hashlib
import json
import os
import platform
import random
import shutil
import subprocess
import sys
import tempfile
import time
from pathlib import Path

REPO = Path(__file__).resolve().parents[2]
DEFAULT_AMD = REPO / "versions/DEV/chdman-candidates/chdman-amd-zen3.exe"
DEFAULT_X64 = REPO / "versions/DEV/chdman-candidates/chdman-x64.exe"
DEFAULT_BASELINE = REPO / "fontes/tools/chdman.exe"
DEFAULT_V4 = REPO / "fontes/tools/chd-v4.exe"
EXPECTED_VERSION = "0.289 (babdfe4c79c631064c0fa7c25fec135add75ad85)"
V4_SOURCE_COMMIT = "a5da980efd1d1143934e322e547b6164edc867e8"


def sha256(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def chd_version(path: Path) -> int:
    with path.open("rb") as f:
        header = f.read(16)
    return int.from_bytes(header[12:16], "big")


def run(exe: Path, args: list[str | Path], timeout: int = 120, cwd: Path | None = None, env: dict | None = None):
    cmd = [str(exe)] + [str(a) for a in args]
    start = time.perf_counter()
    cp = subprocess.run(cmd, cwd=str(cwd) if cwd else None, env=env, capture_output=True,
                        timeout=timeout, text=True, encoding="utf-8", errors="replace")
    cp.elapsed = time.perf_counter() - start
    return cp


def combined(cp) -> str:
    return (cp.stdout or "") + (cp.stderr or "")


def make_raw_sector(index: int, rng: random.Random) -> bytes:
    # Synthetic Mode 2 / 2352-byte sector: not a real game, just deterministic data.
    sync = b"\x00" + b"\xff" * 10 + b"\x00"
    header = bytes([0, (index // 75) % 60, index % 75, 2])
    subheader = b"\x00\x00\x08\x00" * 2
    if index % 5 == 4:
        data = rng.randbytes(2048)
    else:
        data = (f"CHD-SYNTHETIC-SECTOR-{index:06d}-".encode("ascii") * 160)[:2048]
    return sync + header + subheader + data + b"\x00" * 280


def make_fixtures(base: Path) -> dict:
    base.mkdir(parents=True, exist_ok=True)
    rng = random.Random(0xC4D041)
    ps1_bin = base / "ps1.bin"
    with ps1_bin.open("wb") as f:
        for i in range(400):
            f.write(make_raw_sector(i, rng))
    (base / "ps1.cue").write_text(
        'FILE "ps1.bin" BINARY\r\n  TRACK 01 MODE2/2352\r\n    INDEX 01 00:00:00\r\n',
        encoding="ascii", newline="")

    multi_bin = base / "multi.bin"
    with multi_bin.open("wb") as f:
        for i in range(600):
            f.write(make_raw_sector(i, rng))
        for _ in range(200):
            f.write(rng.randbytes(2352))
    (base / "multi.cue").write_text(
        'FILE "multi.bin" BINARY\r\n'
        '  TRACK 01 MODE2/2352\r\n    INDEX 01 00:00:00\r\n'
        '  TRACK 02 AUDIO\r\n    INDEX 01 00:08:00\r\n',
        encoding="ascii", newline="")

    dvd_iso = base / "ps2.iso"
    with dvd_iso.open("wb") as f:
        for i in range(2048):
            if i % 4 == 3:
                f.write(rng.randbytes(2048))
            else:
                f.write((f"CHD-SYNTHETIC-DVD-SECTOR-{i:06d}-".encode("ascii") * 120)[:2048])
    return {
        "ps1_bin": ps1_bin, "ps1_cue": base / "ps1.cue",
        "multi_bin": multi_bin, "multi_cue": base / "multi.cue",
        "dvd_iso": dvd_iso, "root": base,
    }


class Validator:
    def __init__(self, report_path: Path | None, work_root: Path, baseline: Path | None):
        self.tests: list[dict] = []
        self.report_path = report_path
        self.baseline = baseline
        self.work_root = work_root
        self.results_dir = work_root / "results"

    def record(self, binary: str, category: str, name: str, status: str, detail: str, seconds: float = 0.0):
        row = {"binary": binary, "category": category, "name": name, "status": status,
               "detail": detail, "seconds": round(seconds, 3)}
        self.tests.append(row)
        print(f"{status:16} {binary}/{category}/{name}: {detail} ({seconds:.2f}s)")

    def check(self, binary: str, category: str, name: str, ok: bool, detail: str, seconds: float = 0.0):
        self.record(binary, category, name, "PASS" if ok else "FAIL", detail, seconds)

    def expect_no_error(self, cp, text: str = "") -> bool:
        return cp.returncode == 0

    def run_one(self, label: str, exe: Path, fx: dict, meta_binary: Path):
        out = self.results_dir / label
        out.mkdir(parents=True, exist_ok=True)
        if not exe.is_file():
            self.record(label, "binary", "exists", "FAIL", f"missing {exe}")
            return

        # Binary identity and startup/version.
        cp = run(exe, ["-help"], timeout=30)
        help_ok = (EXPECTED_VERSION in combined(cp) and "chdman" in combined(cp).lower()
                   and "Usage:" in combined(cp))
        self.check(label, "startup", "help_version", help_ok,
                   f"sha256={sha256(exe)} size={exe.stat().st_size} rc={cp.returncode}", cp.elapsed)
        cp = run(exe, ["listtemplates"], timeout=30)
        self.check(label, "startup", "listtemplates", cp.returncode == 0,
                   f"rc={cp.returncode}", cp.elapsed)

        # PS1-style single-track CD, v5, default app codecs/hunk/threads.
        ps1_chd = out / "ps1.chd"
        cp = run(exe, ["createcd", "-i", fx["ps1_cue"], "-o", ps1_chd,
                       "-hs", "2448", "-c", "cdlz,cdzs,cdzl,cdfl", "-np", "8"], timeout=120)
        ok = cp.returncode == 0 and ps1_chd.is_file() and chd_version(ps1_chd) == 5
        self.check(label, "cd", "createcd_ps1_v5", ok, f"rc={cp.returncode} version={chd_version(ps1_chd) if ps1_chd.exists() else 'missing'}", cp.elapsed)
        if not ok:
            return
        hash_ps1_chd = sha256(ps1_chd)
        cp = run(exe, ["verify", "-i", ps1_chd], timeout=120)
        self.check(label, "cd", "verify_ps1_v5", cp.returncode == 0 and "Raw SHA1 verification successful" in combined(cp),
                   f"rc={cp.returncode}", cp.elapsed)
        cp = run(exe, ["info", "-i", ps1_chd], timeout=30)
        info_ok = ("File Version: 5" in combined(cp) and "Tag='CHT2'" in combined(cp)
                   and "TRACK:1 TYPE:MODE2_RAW" in combined(cp))
        self.check(label, "cd", "info_ps1_metadata", info_ok, f"rc={cp.returncode}", cp.elapsed)
        out_cue, out_bin = out / "ps1-out.cue", out / "ps1-out.bin"
        cp = run(exe, ["extractcd", "-i", ps1_chd, "-o", out_cue, "-ob", out_bin], timeout=120)
        cue_text = out_cue.read_text(encoding="utf-8", errors="replace") if out_cue.exists() else ""
        ok = (cp.returncode == 0 and out_bin.exists()
              and sha256(out_bin) == sha256(fx["ps1_bin"])
              and "TRACK 01 MODE2/2352" in cue_text and "INDEX 01 00:00:00" in cue_text)
        self.check(label, "cd", "extractcd_ps1_integrity", ok, f"rc={cp.returncode}", cp.elapsed)

        # Two-track BIN/CUE (data + audio) v5.
        multi_chd = out / "multi.chd"
        cp = run(exe, ["createcd", "-i", fx["multi_cue"], "-o", multi_chd,
                       "-hs", "2448", "-c", "cdlz,cdzs,cdzl,cdfl", "-np", "8"], timeout=120)
        ok = cp.returncode == 0 and multi_chd.is_file() and chd_version(multi_chd) == 5
        self.check(label, "cd", "createcd_multitrack_v5", ok, f"rc={cp.returncode}", cp.elapsed)
        if ok:
            cp = run(exe, ["verify", "-i", multi_chd], timeout=120)
            self.check(label, "cd", "verify_multitrack_v5", cp.returncode == 0, f"rc={cp.returncode}", cp.elapsed)
            cp = run(exe, ["info", "-i", multi_chd], timeout=30)
            info = combined(cp)
            ok_info = (info.count("Tag='CHT2'") == 2 and "TRACK:1 TYPE:MODE2_RAW" in info
                       and "TRACK:2 TYPE:AUDIO" in info)
            self.check(label, "cd", "info_multitrack_metadata", ok_info, f"rc={cp.returncode}", cp.elapsed)
            mc, mb = out / "multi-out.cue", out / "multi-out.bin"
            cp = run(exe, ["extractcd", "-i", multi_chd, "-o", mc, "-ob", mb], timeout=120)
            cue_text = mc.read_text(encoding="utf-8", errors="replace") if mc.exists() else ""
            ok = (cp.returncode == 0 and mb.exists() and sha256(mb) == sha256(fx["multi_bin"])
                  and "TRACK 01 MODE2/2352" in cue_text and "TRACK 02 AUDIO" in cue_text
                  and "INDEX 01 00:08:00" in cue_text)
            self.check(label, "cd", "extractcd_multitrack_integrity", ok, f"rc={cp.returncode}", cp.elapsed)

        # PS2-style DVD ISO, v5.
        dvd_chd = out / "dvd.chd"
        cp = run(exe, ["createdvd", "-i", fx["dvd_iso"], "-o", dvd_chd,
                       "-hs", "2048", "-c", "lzma,zstd,zlib,flac", "-np", "8"], timeout=120)
        ok = cp.returncode == 0 and dvd_chd.is_file() and chd_version(dvd_chd) == 5
        self.check(label, "dvd", "createdvd_ps2_v5", ok, f"rc={cp.returncode}", cp.elapsed)
        if ok:
            cp = run(exe, ["verify", "-i", dvd_chd], timeout=120)
            self.check(label, "dvd", "verify_dvd_v5", cp.returncode == 0, f"rc={cp.returncode}", cp.elapsed)
            cp = run(exe, ["extractdvd", "-i", dvd_chd, "-o", out / "ps2-out.iso"], timeout=120)
            ok = cp.returncode == 0 and (out / "ps2-out.iso").exists() and sha256(out / "ps2-out.iso") == sha256(fx["dvd_iso"])
            self.check(label, "dvd", "extractdvd_integrity", ok, f"rc={cp.returncode}", cp.elapsed)
            cp = run(exe, ["info", "-i", dvd_chd], timeout=30)
            self.check(label, "dvd", "info_dvd_v5", "File Version: 5" in combined(cp) and "4,194,304" in combined(cp),
                       f"rc={cp.returncode}", cp.elapsed)

        # CHD v4 reading/verification via existing synthetic v4 converter.
        for kind, src, original, out_name in [
            ("cd_v4", ps1_chd, fx["ps1_bin"], "ps1-v4"),
            ("multitrack_v4", multi_chd, fx["multi_bin"], "multi-v4"),
            ("dvd_v4", dvd_chd, fx["dvd_iso"], "dvd-v4"),
        ]:
            if not src.exists():
                continue
            v4_chd = out / (out_name + ".chd")
            cp = run(meta_binary, [src, v4_chd], timeout=120)
            if cp.returncode != 0 or not v4_chd.exists():
                self.check(label, "v4", kind + "_convert", False, f"chd-v4 rc={cp.returncode}", cp.elapsed)
                continue
            self.check(label, "v4", kind + "_convert", chd_version(v4_chd) == 4,
                       f"version={chd_version(v4_chd)}", cp.elapsed)
            cp = run(exe, ["verify", "-i", v4_chd], timeout=120)
            self.check(label, "v4", kind + "_verify", cp.returncode == 0, f"rc={cp.returncode}", cp.elapsed)
            if kind == "dvd_v4":
                extracted = out / "dvd-v4-out.iso"
                cp = run(exe, ["extractdvd", "-i", v4_chd, "-o", extracted], timeout=120)
            else:
                extracted = out / (out_name + ".bin")
                cp = run(exe, ["extractcd", "-i", v4_chd, "-o", out / (out_name + ".cue"), "-ob", extracted], timeout=120)
            ok = cp.returncode == 0 and extracted.exists() and sha256(extracted) == sha256(original)
            self.check(label, "v4", kind + "_extract", ok, f"rc={cp.returncode}", cp.elapsed)
            cp = run(exe, ["info", "-i", v4_chd], timeout=30)
            self.check(label, "v4", kind + "_info", "File Version: 4" in combined(cp), f"rc={cp.returncode}", cp.elapsed)
            if kind in ("cd_v4", "multitrack_v4"):
                m5, m4 = out / (out_name + "-cht2-v5.bin"), out / (out_name + "-cht2-v4.bin")
                cp1 = run(exe, ["dumpmeta", "-i", src, "-t", "CHT2", "-ix", "0", "-o", m5, "-f"], timeout=30)
                cp2 = run(exe, ["dumpmeta", "-i", v4_chd, "-t", "CHT2", "-ix", "0", "-o", m4, "-f"], timeout=30)
                ok = cp1.returncode == 0 and cp2.returncode == 0 and m5.exists() and m4.exists() and m5.read_bytes() == m4.read_bytes()
                self.check(label, "v4", kind + "_metadata_chT2_preserved", ok, f"bytes={m5.stat().st_size if m5.exists() else 0} match={ok}", cp1.elapsed + cp2.elapsed)

        # Metadata add/dump/copy preservation on an uncompressed v5 CHD (v5 metadata writes require uncompressed).
        raw_chd = out / "raw-meta.chd"
        cp = run(exe, ["createcd", "-i", fx["ps1_cue"], "-o", raw_chd, "-hs", "2448", "-c", "none", "-np", "4"], timeout=120)
        if cp.returncode == 0 and raw_chd.exists():
            text = "DiscForge preservation ção 日本語"
            cp_add = run(exe, ["addmeta", "-i", raw_chd, "-t", "DFT1", "-vt", text], timeout=30)
            dft_out = out / "dft1.bin"
            cp_dump = run(exe, ["dumpmeta", "-i", raw_chd, "-t", "DFT1", "-o", dft_out, "-f"], timeout=30)
            meta_ok = (cp_add.returncode == 0 and cp_dump.returncode == 0 and dft_out.exists()
                       and dft_out.read_bytes().rstrip(b"\x00") == text.encode("utf-8"))
            self.check(label, "metadata", "addmeta_dumpmeta_utf8", meta_ok, f"add={cp_add.returncode} dump={cp_dump.returncode}", cp_add.elapsed + cp_dump.elapsed)
            bfile = out / "binary-meta.bin"
            bdata = bytes(range(256)) * 4
            bfile.write_bytes(bdata)
            cp_add2 = run(exe, ["addmeta", "-i", raw_chd, "-t", "DFB1", "-vf", bfile], timeout=30)
            dfb_out = out / "dfb1.bin"
            cp_dump2 = run(exe, ["dumpmeta", "-i", raw_chd, "-t", "DFB1", "-o", dfb_out, "-f"], timeout=30)
            ok = (cp_add2.returncode == 0 and cp_dump2.returncode == 0 and dfb_out.exists() and dfb_out.read_bytes() == bdata)
            self.check(label, "metadata", "addmeta_dumpmeta_binary", ok, f"add={cp_add2.returncode} dump={cp_dump2.returncode}", cp_add2.elapsed + cp_dump2.elapsed)
            copy_chd = out / "raw-meta-copy.chd"
            cp_copy = run(exe, ["copy", "-i", raw_chd, "-o", copy_chd, "-hs", "2448", "-c", "cdzl"], timeout=120)
            cp_ver = run(exe, ["verify", "-i", copy_chd], timeout=120) if copy_chd.exists() else None
            cp_d1 = run(exe, ["dumpmeta", "-i", copy_chd, "-t", "DFT1", "-o", out / "copy-dft1.bin", "-f"], timeout=30) if copy_chd.exists() else None
            cp_d2 = run(exe, ["dumpmeta", "-i", copy_chd, "-t", "DFB1", "-o", out / "copy-dfb1.bin", "-f"], timeout=30) if copy_chd.exists() else None
            ok = (cp_copy.returncode == 0 and copy_chd.exists() and cp_ver and cp_ver.returncode == 0
                  and cp_d1 and cp_d1.returncode == 0 and cp_d2 and cp_d2.returncode == 0
                  and (out / "copy-dft1.bin").read_bytes().rstrip(b"\x00") == text.encode("utf-8")
                  and (out / "copy-dfb1.bin").read_bytes() == bdata)
            self.check(label, "metadata", "copy_preserves_metadata", ok, f"copy={cp_copy.returncode}", cp_copy.elapsed)

        # Spaces and near-MAX_PATH ASCII path.
        space_dir = out / "folder with spaces" / "sub folder with spaces"
        space_dir.mkdir(parents=True, exist_ok=True)
        for name in ("ps1.bin", "ps1.cue"):
            shutil.copyfile(fx["root"] / name, space_dir / ("disc image with spaces" + Path(name).suffix))
        # rename binary referenced by CUE
        (space_dir / "disc image with spaces.cue").write_text(
            'FILE "disc image with spaces.bin" BINARY\r\n  TRACK 01 MODE2/2352\r\n    INDEX 01 00:00:00\r\n',
            encoding="ascii", newline="")
        s_chd = space_dir / "disc image output.chd"
        cp = run(exe, ["createcd", "-i", space_dir / "disc image with spaces.cue", "-o", s_chd, "-hs", "2448", "-np", "4"], timeout=120)
        ok = cp.returncode == 0 and s_chd.exists()
        self.check(label, "paths", "spaces_create", ok, f"rc={cp.returncode}", cp.elapsed)
        if ok:
            cp = run(exe, ["verify", "-i", s_chd], timeout=120)
            cp2 = run(exe, ["extractcd", "-i", s_chd, "-o", space_dir / "extracted cue.cue", "-ob", space_dir / "extracted bin.bin"], timeout=120)
            ok = cp.returncode == 0 and cp2.returncode == 0 and sha256(space_dir / "extracted bin.bin") == sha256(fx["ps1_bin"])
            self.check(label, "paths", "spaces_verify_extract", ok, f"rc={cp.returncode}/{cp2.returncode}", cp.elapsed + cp2.elapsed)

        # Near-Windows MAX_PATH ASCII path (long filename/directories, no Unicode).
        long_root = out / "long path test"
        long_root.mkdir(parents=True, exist_ok=True)
        # Ensure full cue path is around 235-245 characters.
        pad_dir = ("long directory name with spaces " * 4).strip()
        pad_file = ("long file name with spaces " * 3).strip()
        long_dir = long_root / pad_dir
        long_dir.mkdir(parents=True, exist_ok=True)
        long_bin = long_dir / (pad_file + ".bin")
        long_cue = long_dir / (pad_file + ".cue")
        if len(str(long_cue)) > 255:
            pad_file = pad_file[: max(10, 255 - len(str(long_dir)) - 8)]
            long_bin = long_dir / (pad_file + ".bin")
            long_cue = long_dir / (pad_file + ".cue")
        shutil.copyfile(fx["ps1_bin"], long_bin)
        long_cue.write_text(f'FILE "{long_bin.name}" BINARY\r\n  TRACK 01 MODE2/2352\r\n    INDEX 01 00:00:00\r\n',
                            encoding="ascii", newline="")
        long_chd = long_dir / "long output.chd"
        cp = run(exe, ["createcd", "-i", long_cue, "-o", long_chd, "-hs", "2448", "-np", "4"], timeout=120)
        ok = cp.returncode == 0 and long_chd.exists()
        if ok:
            cpv = run(exe, ["verify", "-i", long_chd], timeout=120)
            cpe = run(exe, ["extractcd", "-i", long_chd, "-o", long_dir / "long out.cue", "-ob", long_dir / "long out.bin"], timeout=120)
            ok = cpv.returncode == 0 and cpe.returncode == 0 and sha256(long_dir / "long out.bin") == sha256(fx["ps1_bin"])
            detail = f"cue_path_len={len(str(long_cue))} chd_path_len={len(str(long_chd))} rc={cp.returncode}/{cpv.returncode}/{cpe.returncode}"
        else:
            detail = f"cue_path_len={len(str(long_cue))} rc={cp.returncode}"
        self.check(label, "paths", "long_ascii_path", ok, detail, cp.elapsed)

        # Direct Unicode paths (expected inherited MAME Windows limitation) and 8.3 alias workaround.
        uni_root = out / "Validação ção 日本語 🚀"
        uni_root.mkdir(parents=True, exist_ok=True)
        uni_cue = uni_root / "disco ção 日本語 🚀.cue"
        uni_bin = uni_root / "disco ção 日本語 🚀.bin"
        shutil.copyfile(fx["ps1_bin"], uni_bin)
        uni_cue.write_text('FILE "' + uni_bin.name + '" BINARY\r\n  TRACK 01 MODE2/2352\r\n    INDEX 01 00:00:00\r\n',
                           encoding="utf-8", newline="")
        uni_chd = uni_root / "saída ção 日本語 🚀.chd"
        cp = run(exe, ["createcd", "-i", uni_cue, "-o", uni_chd, "-hs", "2448", "-np", "4"], timeout=120)
        if cp.returncode == 0 and uni_chd.exists():
            cpv = run(exe, ["verify", "-i", uni_chd], timeout=120)
            cpe = run(exe, ["extractcd", "-i", uni_chd, "-o", uni_root / "extraído ção.cue", "-ob", uni_root / "extraído ção.bin"], timeout=120)
            ok = cpv.returncode == 0 and cpe.returncode == 0 and sha256(uni_root / "extraído ção.bin") == sha256(fx["ps1_bin"])
            self.record(label, "paths", "unicode_direct", "PASS" if ok else "FAIL", f"rc={cp.returncode}/{cpv.returncode}/{cpe.returncode}", cp.elapsed)
        else:
            # Confirm the documented MAME Windows ANSI-path limitation; if a legacy baseline
            # binary is supplied, require it to show the same failure (no regression).
            base_status = None
            if self.baseline and self.baseline.is_file():
                b_chd = uni_root / "baseline.chd"
                bc = run(self.baseline, ["createcd", "-i", uni_cue, "-o", b_chd, "-hs", "2448", "-np", "4"], timeout=120)
                base_status = bc.returncode
            status = "KNOWN_LIMITATION" if cp.returncode != 0 and (base_status is None or base_status == cp.returncode) else "FAIL"
            self.record(label, "paths", "unicode_direct", status,
                        f"rc={cp.returncode} baseline_rc={base_status} direct ANSI-path failure inherited from MAME Windows file APIs; app integration uses ASCII-safe staging; see unicode_short_alias", cp.elapsed)

        # 8.3 short path alias into the same Unicode directory.
        def short_path(p: Path) -> str | None:
            if os.name != "nt":
                return None
            buf = ctypes.create_unicode_buffer(32768)
            n = ctypes.windll.kernel32.GetShortPathNameW(str(p), buf, len(buf))
            val = buf.value if n and n < len(buf) else None
            if val and val != str(p) and val.isascii():
                return val
            return None

        short_dir = short_path(uni_root)
        short_cue = short_path(uni_cue)
        if short_dir and short_cue:
            short_bin = short_path(uni_bin)
            s_chd = Path(short_dir) / "alias.chd"
            cp = run(exe, ["createcd", "-i", short_cue, "-o", s_chd, "-hs", "2448", "-np", "4"], timeout=120)
            if cp.returncode == 0 and s_chd.exists():
                cpv = run(exe, ["verify", "-i", s_chd], timeout=120)
                cpe = run(exe, ["extractcd", "-i", s_chd, "-o", Path(short_dir) / "alias.cue", "-ob", Path(short_dir) / "alias.bin"], timeout=120)
                # The directory is Unicode; extracted file is physically in it, accessible via short alias.
                ok = (cpv.returncode == 0 and cpe.returncode == 0
                      and sha256(Path(short_dir) / "alias.bin") == sha256(fx["ps1_bin"]))
                self.check(label, "paths", "unicode_via_8_3_alias", ok, f"rc={cp.returncode}/{cpv.returncode}/{cpe.returncode}", cp.elapsed)
            else:
                self.check(label, "paths", "unicode_via_8_3_alias", False, f"rc={cp.returncode}", cp.elapsed)
        else:
            self.record(label, "paths", "unicode_via_8_3_alias", "SKIP", "8.3 short path alias not available", 0)

        # Error handling.
        cp = run(exe, ["verify", "-i", fx["root"] / "does-not-exist.chd"], timeout=30)
        self.check(label, "errors", "missing_input", cp.returncode != 0 and "No such file" in combined(cp), f"rc={cp.returncode}", cp.elapsed)
        cp = run(exe, ["createcd", "-i", fx["root"] / "does-not-exist.cue", "-o", out / "never.chd"], timeout=30)
        self.check(label, "errors", "missing_cue", cp.returncode != 0, f"rc={cp.returncode}", cp.elapsed)
        bad_chd = out / "corrupt.chd"
        raw = bytearray(ps1_chd.read_bytes())
        if len(raw) > 100:
            raw[len(raw) // 2] ^= 0xff
        bad_chd.write_bytes(raw)
        cp = run(exe, ["verify", "-i", bad_chd], timeout=120)
        self.check(label, "errors", "corrupt_chd_rejected", cp.returncode != 0, f"rc={cp.returncode}", cp.elapsed)
        before = sha256(ps1_chd)
        cp = run(exe, ["createcd", "-i", fx["ps1_cue"], "-o", ps1_chd, "-hs", "2448", "-np", "4"], timeout=120)
        self.check(label, "errors", "existing_output_rejected", cp.returncode != 0 and "already exists" in combined(cp) and sha256(ps1_chd) == before,
                   f"rc={cp.returncode}", cp.elapsed)
        cp = run(exe, ["not-a-real-command"], timeout=30)
        self.check(label, "errors", "invalid_command", cp.returncode != 0, f"rc={cp.returncode}", cp.elapsed)

        # Save expected hashes/state for cross-check.
        self._state = getattr(self, "_state", {})
        self._state[label] = {"dir": out, "ps1_chd": ps1_chd, "multi_chd": multi_chd, "dvd_chd": dvd_chd}

    def cross_check(self, binaries: dict[str, Path], fx: dict):
        labels = list(binaries.keys())
        if len(labels) < 2:
            return
        a, b = labels[0], labels[1]
        for producer, verifier in [(a, b), (b, a)]:
            st = getattr(self, "_state", {}).get(producer, {})
            exe = binaries[verifier]
            ok_all = True
            details = []
            elapsed = 0.0
            expected = {"ps1": fx["ps1_bin"], "multitrack": fx["multi_bin"], "dvd": fx["dvd_iso"]}
            for name, src in [("ps1", st.get("ps1_chd")), ("multitrack", st.get("multi_chd")), ("dvd", st.get("dvd_chd"))]:
                if not src or not Path(src).exists():
                    ok_all = False; details.append(f"{name}=missing"); continue
                cp = run(exe, ["verify", "-i", src], timeout=120)
                elapsed += cp.elapsed
                if cp.returncode != 0:
                    ok_all = False; details.append(f"{name}_verify={cp.returncode}")
                if name == "dvd":
                    out = Path(st["dir"]) / "cross-dvd.iso"
                    cpe = run(exe, ["extractdvd", "-i", src, "-o", out], timeout=120)
                else:
                    out = Path(st["dir"]) / f"cross-{name}.bin"
                    cpe = run(exe, ["extractcd", "-i", src, "-o", Path(st["dir"]) / f"cross-{name}.cue", "-ob", out], timeout=120)
                elapsed += cpe.elapsed
                if cpe.returncode != 0 or not out.exists():
                    ok_all = False; details.append(f"{name}_extract={cpe.returncode}")
                elif sha256(out) != sha256(expected[name]):
                    ok_all = False; details.append(f"{name}_hash_mismatch")
                else:
                    details.append(f"{name}=ok")
            self.check(verifier, "compat", f"reads_{producer}_outputs", ok_all, " ".join(details), elapsed)


def environment_info() -> dict:
    info = {
        "platform": platform.platform(),
        "python": sys.version.split()[0],
        "logical_cpus": os.cpu_count(),
    }
    try:
        import winreg
        key = winreg.OpenKey(winreg.HKEY_LOCAL_MACHINE, r"HARDWARE\DESCRIPTION\System\CentralProcessor\0")
        info["cpu"] = winreg.QueryValueEx(key, "ProcessorNameString")[0].strip()
        winreg.CloseKey(key)
    except Exception:
        pass
    if os.name == "nt":
        try:
            info["acp"] = ctypes.windll.kernel32.GetACP()
        except Exception:
            pass
    return info


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--amd", default=str(DEFAULT_AMD))
    parser.add_argument("--x64", default=str(DEFAULT_X64))
    parser.add_argument("--baseline", default=str(DEFAULT_BASELINE))
    parser.add_argument("--v4", default=str(DEFAULT_V4))
    parser.add_argument("--work-dir", default=None)
    parser.add_argument("--keep", action="store_true")
    parser.add_argument("--json", default=None)
    args = parser.parse_args()

    base = Path(args.work_dir) if args.work_dir else Path(tempfile.mkdtemp(prefix="discforge-chdman-validate-"))
    if base.exists() and args.work_dir:
        shutil.rmtree(base)
    if not base.exists():
        base.mkdir(parents=True)

    v = Validator(Path(args.json) if args.json else None, base, Path(args.baseline))
    fx = make_fixtures(base / "fixtures")
    binaries = {"amd-zen3": Path(args.amd), "x64": Path(args.x64)}
    meta_binary = Path(args.v4)
    if not meta_binary.is_file():
        print(f"Missing v4 converter: {meta_binary}", file=sys.stderr)
        return 2
    for label, exe in binaries.items():
        v.run_one(label, exe, fx, meta_binary)
    v.cross_check(binaries, fx)

    counts: dict[str, int] = {}
    for row in v.tests:
        counts[row["status"]] = counts.get(row["status"], 0) + 1
    summary = {"environment": environment_info(), "binaries": {}, "summary": counts, "tests": v.tests}
    for label, exe in binaries.items():
        if exe.is_file():
            st = exe.stat()
            summary["binaries"][label] = {"path": str(exe), "sha256": sha256(exe), "bytes": st.st_size}
    print("SUMMARY", counts)
    if v.report_path:
        v.report_path.parent.mkdir(parents=True, exist_ok=True)
        v.report_path.write_text(json.dumps(summary, indent=2, ensure_ascii=False), encoding="utf-8")
        print("Report:", v.report_path)
    if args.keep or not args.work_dir:
        print("Work dir:", base)
    else:
        shutil.rmtree(base, ignore_errors=True)
    return 1 if counts.get("FAIL", 0) else 0


if __name__ == "__main__":
    raise SystemExit(main())
