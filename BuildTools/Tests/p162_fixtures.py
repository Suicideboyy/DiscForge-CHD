"""Deterministic synthetic fixtures for P1.6.2 incremental index/auto-lookup tests."""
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


def zip_with(path: Path, entries: dict[str, bytes], compression=zipfile.ZIP_DEFLATED) -> None:
    with zipfile.ZipFile(path, "w", compression=compression) as z:
        for name, data in entries.items():
            z.writestr(name, data)


def build_selection_fixtures(root: Path) -> Path:
    root = Path(root)
    if root.exists():
        shutil.rmtree(root)
    root.mkdir(parents=True)
    for i in range(1, 7):
        serial = f"SLUS-300{i:02d}"
        zip_with(root / f"Auto {i} Game (USA).zip",
                 {f"{serial}.iso": iso_bytes("PS1" if i <= 3 else "PS2", serial)})
    return root


def build_incremental_fixtures(root: Path) -> Path:
    root = Path(root)
    if root.exists():
        shutil.rmtree(root)
    root.mkdir(parents=True)
    (root / "Alpha.iso").write_bytes(iso_bytes("PS1", "SLUS-40001"))
    zip_with(root / "Bravo (USA).zip", {"SLUS-40002.iso": iso_bytes("PS2", "SLUS-40002")})
    zip_with(root / "Charlie (USA).zip", {"SLUS-40003.iso": iso_bytes("PS1", "SLUS-40003")})
    return root


def mutate_incremental_fixtures(root: Path) -> dict:
    root = Path(root)
    # Modify existing archive, add a new archive, delete another; first item stays unchanged.
    zip_with(root / "Bravo (USA).zip", {"SLUS-40009.iso": iso_bytes("PS2", "SLUS-40009")})
    (root / "Bravo (USA).zip").touch()
    zip_with(root / "Delta (USA).zip", {"SLUS-40004.iso": iso_bytes("PS1", "SLUS-40004")})
    (root / "Charlie (USA).zip").unlink()
    return {
        "modified": "Bravo (USA).zip",
        "new": "Delta (USA).zip",
        "removed": "Charlie (USA).zip",
        "serial": "SLUS-40009",
    }


def build_many_archives(root: Path, count: int = 150) -> Path:
    root = Path(root)
    if root.exists():
        shutil.rmtree(root)
    root.mkdir(parents=True)
    data = iso_bytes("PS1", "SLUS-41111", size=4096)
    for i in range(count):
        zip_with(root / f"Close {i:03d}.zip", {f"{i:03d}.bin": data}, compression=zipfile.ZIP_STORED)
    return root


def write_preferences(data_root: Path, input_folder: str, output_folder: str,
                      online: bool = False, auto_identify: bool = False,
                      load_covers: bool = False, language: str = "en") -> Path:
    pref_dir = Path(data_root) / "DiscForge CHD"
    pref_dir.mkdir(parents=True, exist_ok=True)
    prefs = {
        "SchemaVersion": 2,
        "Input": input_folder, "Output": output_folder,
        "Language": language, "Online": online, "AutoIdentify": auto_identify,
        "LoadCovers": load_covers, "SaveCover": False, "DeleteOriginal": False,
        "Profile": "", "CustomProfiles": [],
        "ChdmanPreference": "auto", "ManualThreadsAuto": True,
        "ExtractionLimitMiB": 0,
    }
    path = pref_dir / "preferences.json"
    path.write_text(json.dumps(prefs, indent=2), encoding="utf-8")
    return path
