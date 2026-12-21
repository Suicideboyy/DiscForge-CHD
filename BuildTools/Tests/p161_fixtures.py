"""Deterministic synthetic fixtures for P1.6.1 archive/selection tests.

All payloads are synthetic ISO/RAW patterns with test serials; no game data.
"""
from __future__ import annotations

import json
import shutil
import struct
import zipfile
from pathlib import Path


def iso_bytes(system: str, serial: str, size: int = 65536) -> bytes:
    sector_size = 2048
    sectors = bytearray(32 * sector_size)
    pvd = memoryview(sectors)[16 * sector_size:17 * sector_size]
    pvd[0] = 1
    pvd[1:6] = b"CD001"
    pvd[6] = 1
    pvd[156] = 34
    struct.pack_into("<I", pvd, 158, 18)
    struct.pack_into(">I", pvd, 162, 18)
    struct.pack_into("<I", pvd, 166, sector_size)
    struct.pack_into(">I", pvd, 170, sector_size)
    term = memoryview(sectors)[17 * sector_size:18 * sector_size]
    term[0] = 255
    term[1:6] = b"CD001"
    term[6] = 1
    boot = "BOOT2 = cdrom0:\\\\" if system == "PS2" else "BOOT = cdrom:\\\\"
    code = serial.split("-")[0] + "_" + serial.split("-")[1][:3] + "." + serial.split("-")[1][3:]
    cnf = f"{boot}{code};1\r\n".encode("ascii")
    name = b"SYSTEM.CNF;1"
    rec_len = 33 + len(name)
    if rec_len % 2:
        rec_len += 1
    root = memoryview(sectors)[18 * sector_size:19 * sector_size]
    root[0] = rec_len
    struct.pack_into("<I", root, 2, 19)
    struct.pack_into(">I", root, 6, 19)
    struct.pack_into("<I", root, 10, len(cnf))
    struct.pack_into(">I", root, 14, len(cnf))
    root[28:32] = bytes([1, 0, 0, 0])
    root[32] = len(name)
    root[33:33 + len(name)] = name
    sectors[19 * sector_size:19 * sector_size + len(cnf)] = cnf
    data = bytes(sectors)
    if size > len(data):
        data += b"\x00" * (size - len(data))
    return data[:size]


def _raw_mode2_sector(lba: int, payload: bytes) -> bytes:
    sector = bytearray(2352)
    sector[1:11] = b"\xff" * 10
    sector[12] = lba // (75 * 60)
    sector[13] = (lba // 75) % 60
    sector[14] = lba % 75
    sector[15] = 2
    sector[24:24 + len(payload)] = payload
    return bytes(sector)


def _zip_with(path: Path, entries: dict[str, bytes], compression=zipfile.ZIP_DEFLATED) -> None:
    with zipfile.ZipFile(path, "w", compression=compression) as z:
        for name, data in entries.items():
            z.writestr(name, data)


def build_ui_fixtures(root: Path) -> Path:
    root = Path(root)
    if root.exists():
        shutil.rmtree(root)
    root.mkdir(parents=True)
    _zip_with(root / "Arc One (USA).zip",
              {"SLUS-00594.iso": iso_bytes("PS1", "SLUS-00594")})
    _zip_with(root / "Arc Two (Europe).zip",
              {"SLUS-20001.iso": iso_bytes("PS2", "SLUS-20001")})
    _zip_with(root / "No Header Fallback (USA).zip",
              {"data.bin": b"\x00" * 2048})
    _zip_with(root / "SLUS-00002.zip",
              {"SLUS-00002.iso": b"\x00" * 4096})
    iso3 = iso_bytes("PS1", "SLUS-00003")
    raw = bytearray()
    for lba in range(32):
        raw += _raw_mode2_sector(lba, iso3[lba * 2048:(lba + 1) * 2048])
    _zip_with(root / "Cue Archive.zip", {
        "disc.cue": b'FILE "track.bin" BINARY\r\n  TRACK 01 MODE2/2352\r\n    INDEX 01 00:00:00\r\n',
        "track.bin": bytes(raw),
    })
    _zip_with(root / "Arc Threee (USA).zip", {"readme.txt": b"fixture"})
    _zip_with(root / "Offline Arc (USA).zip",
              {"SLUS-00595.iso": iso_bytes("PS1", "SLUS-00595")})
    for i in range(1, 13):
        _zip_with(root / f"Filler {i:02d}.zip", {"readme.txt": b"filler"})
    return root


def write_preferences(data_root: Path, collapsed: bool | None = None,
                      custom_profiles: list[dict] | None = None) -> Path:
    pref_dir = Path(data_root) / "DiscForge CHD"
    pref_dir.mkdir(parents=True, exist_ok=True)
    if custom_profiles is None:
        custom_profiles = [{
            "Id": "custom:11111111111111111111111111111111",
            "Name": "Legacy Kept",
            "Platform": "PS2", "Media": "Auto", "Version": "v5",
            "CdCodecs": "cdzs", "DvdCodecs": "zstd", "CdHunk": 19584, "DvdHunk": 4096,
        }]
    prefs = {
        "SchemaVersion": 2,
        "Input": "", "Output": "",
        "Language": "en", "Online": True, "AutoIdentify": True, "LoadCovers": True,
        "SaveCover": False, "DeleteOriginal": False,
        "Profile": "", "CustomProfiles": custom_profiles,
        "ChdmanPreference": "auto", "ManualThreadsAuto": True,
        "ExtractionLimitMiB": 0,
    }
    if collapsed is not None:
        prefs["CompressionOptionsExpanded"] = collapsed
    path = pref_dir / "preferences.json"
    path.write_text(json.dumps(prefs, indent=2), encoding="utf-8")
    return path
