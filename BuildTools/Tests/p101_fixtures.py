#!/usr/bin/env python3
"""Deterministic representative mixed-content fixtures for P1.0.1 benchmarks/UI evidence.

Composition includes structured text records, high-entropy pseudo-random data,
repeated blocks, zero/low-entropy runs and per-sector PCM-like audio data. CD
fixtures are multi-track raw MODE2/2352 BIN/CUE with two PCM audio tracks;
PS2 ISO fixtures have a minimal valid ISO9660 PVD/root/SYSTEM.CNF header;
DVD-shaped fixtures are 2048-byte sector images with the same mixed payload.
"""
from __future__ import annotations

import hashlib
import math
import random
import struct
from pathlib import Path

SECTOR = 2048
RAW = 2352
SINE_SIZE = 2048


def sha256(path: Path) -> str:
    h = hashlib.sha256()
    with Path(path).open("rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


class MixedContent:
    def __init__(self, seed: int = 20261219):
        rng = random.Random(seed)
        self.entropy = rng.randbytes(1 << 20)
        self.fixed_repeated = (b"DISCFORGE-P1.0.1-REPEATED-BLOCK-" * 100)[:SECTOR]
        self.sine = [int(12000 * math.sin(2.0 * math.pi * i / SINE_SIZE)) for i in range(SINE_SIZE)]
        self.counter = 0
        self.bytes = 0

    def _pcm_block(self, index: int, size: int = SECTOR) -> bytes:
        """Per-sector PCM-like sample data with shifting phase/frequency/stride.

        Every PCM sector differs: phase advances with sector index, stride selects
        a different waveform frequency and amplitude envelope varies deterministically.
        """
        count = size // 2
        phase = (index * 197 + 31) % SINE_SIZE
        stride = 1 + (index % 7)
        amp_num = 55 + (index * 13) % 45  # 55..99% amplitude
        amp_den = 100
        inner = [self.sine[(phase + k * stride) % SINE_SIZE] * amp_num // amp_den for k in range(count)]
        frames = count // 2
        # Stereo-like slight phase/offset difference between alternating samples.
        samples = []
        for i in range(frames):
            samples.append(inner[2 * i])
            samples.append((inner[2 * i + 1] + self.sine[(phase + (i + 377)) % SINE_SIZE]) // 2)
        return struct.pack("<" + "h" * len(samples), *samples)

    def next_block(self, size: int = SECTOR) -> bytes:
        index = self.counter
        self.counter += 1
        slot = index % 10
        if slot in (0, 1):
            line = f"REC|{index:08d}|structured|discforge|profile|fixture|value={index * 37 % 9973:04d}\n"
            data = (line * ((size // len(line)) + 2)).encode("ascii")[:size]
        elif slot in (2, 3):
            offset = (index * 7919) % (len(self.entropy) - size)
            data = self.entropy[offset:offset + size]
        elif slot in (4, 5):
            data = self.fixed_repeated[:size]
        elif slot == 6:
            data = (b"\x00" * (size // 2)) + bytes((i * 17) & 0x0F for i in range(size - size // 2))
        else:
            data = self._pcm_block(index, size)
        self.bytes += len(data)
        return data


def _iso_header(system: str, serial: str) -> bytearray:
    sectors = bytearray(32 * SECTOR)
    pvd = 16 * SECTOR
    sectors[pvd] = 1
    sectors[pvd + 1:pvd + 6] = b"CD001"
    sectors[pvd + 6] = 1
    sectors[pvd + 156] = 34
    sectors[pvd + 158:pvd + 162] = (18).to_bytes(4, "little")
    sectors[pvd + 162:pvd + 166] = (18).to_bytes(4, "big")
    sectors[pvd + 166:pvd + 170] = SECTOR.to_bytes(4, "little")
    sectors[pvd + 170:pvd + 174] = SECTOR.to_bytes(4, "big")
    term = 17 * SECTOR
    sectors[term] = 255
    sectors[term + 1:term + 6] = b"CD001"
    sectors[term + 6] = 1
    boot = "BOOT2 = cdrom0:\\" if system == "PS2" else "BOOT = cdrom:\\"
    parts = serial.split("-")
    code = parts[0] + "_" + parts[1][:3] + "." + parts[1][3:]
    cnf = (boot + code + ";1\r\n").encode("ascii")
    name = b"SYSTEM.CNF;1"
    rec_len = 33 + len(name)
    if rec_len % 2:
        rec_len += 1
    root = 18 * SECTOR
    sectors[root] = rec_len
    sectors[root + 2:root + 6] = (19).to_bytes(4, "little")
    sectors[root + 6:root + 10] = (19).to_bytes(4, "big")
    sectors[root + 10:root + 14] = len(cnf).to_bytes(4, "little")
    sectors[root + 14:root + 18] = len(cnf).to_bytes(4, "big")
    sectors[root + 28] = 1
    sectors[root + 32] = len(name)
    sectors[root + 33:root + 33 + len(name)] = name
    sectors[19 * SECTOR:19 * SECTOR + len(cnf)] = cnf
    return sectors


def write_mixed_iso(path: Path, size_mb: int = 64, system: str = "PS2", serial: str = "TEST-20001",
                    seed: int = 20261219) -> dict:
    path = Path(path)
    path.parent.mkdir(parents=True, exist_ok=True)
    total_sectors = max(32, (int(size_mb) * 1024 * 1024) // SECTOR)
    content = MixedContent(seed)
    header = _iso_header(system, serial)
    with path.open("wb") as f:
        f.write(header)
        buffer = bytearray()
        for _ in range(32, total_sectors):
            buffer += content.next_block(SECTOR)
            if len(buffer) >= (1 << 20):
                f.write(buffer)
                buffer.clear()
        if buffer:
            f.write(buffer)
    return {
        "path": str(path), "kind": "mixed-iso", "bytes": path.stat().st_size,
        "sha256": sha256(path), "system": system, "serial": serial,
        "sector_bytes": SECTOR, "minimal_iso9660": True, "composition": [
            "structured records 20%", "high-entropy 20%", "repeated blocks 20%",
            "low-entropy/zero 10%", "per-sector PCM-like audio 30%"
        ]
    }


def _msf(frames: int) -> str:
    frames = int(frames)
    return f"{frames // (75 * 60):02d}:{(frames // 75) % 60:02d}:{frames % 75:02d}"


def write_multitrack_cd(base_dir: Path, size_mb: int = 64, seed: int = 20261219) -> dict:
    base_dir = Path(base_dir)
    base_dir.mkdir(parents=True, exist_ok=True)
    bin_path = base_dir / "disc.bin"
    cue_path = base_dir / "disc.cue"
    content = MixedContent(seed)
    data_sectors = max(75, (int(size_mb) * 1024 * 1024) // RAW)
    audio_per_track = 600
    raw = bytearray()
    with bin_path.open("wb") as f:
        for lba in range(data_sectors):
            payload = content.next_block(SECTOR)
            header = bytearray(RAW)
            header[1:11] = b"\xff" * 10
            header[12:14] = bytes([lba // (75 * 60), (lba // 75) % 60])
            header[14] = lba % 75
            header[15] = 2
            header[24:24 + SECTOR] = payload
            raw += header
            if len(raw) >= (1 << 20):
                f.write(raw)
                raw.clear()
        for track in range(2):
            for frame in range(audio_per_track):
                samples = []
                for sample in range(RAW // 4):
                    angle = 2.0 * math.pi * ((frame * 588 + sample) * (330 + track * 110) / 44100.0)
                    left = int(13000 * math.sin(angle))
                    right = int(11000 * math.sin(angle * 0.5 + 0.7))
                    samples.extend((left, right))
                raw += struct.pack("<" + "h" * len(samples), *samples)
                if len(raw) >= (1 << 20):
                    f.write(raw)
                    raw.clear()
        if raw:
            f.write(raw)
    cue = (
        'FILE "disc.bin" BINARY\r\n'
        '  TRACK 01 MODE2/2352\r\n'
        '    INDEX 01 00:00:00\r\n'
        '  TRACK 02 AUDIO\r\n'
        f'    INDEX 01 {_msf(data_sectors)}\r\n'
        '  TRACK 03 AUDIO\r\n'
        f'    INDEX 01 {_msf(data_sectors + audio_per_track)}\r\n'
    )
    cue_path.write_text(cue, encoding="ascii", newline="")
    return {
        "path": str(bin_path), "cue": str(cue_path), "kind": "multitrack-cd-raw",
        "bytes": bin_path.stat().st_size, "cue_bytes": cue_path.stat().st_size,
        "sha256": sha256(bin_path), "cue_sha256": sha256(cue_path),
        "data_sectors": data_sectors, "audio_tracks": 2, "audio_sectors_each": audio_per_track,
        "composition": [
            "data track raw MODE2/2352 with structured 20% / high-entropy 20% / repeated 20% / low-entropy 10% / per-sector PCM-like 30%",
            "2 PCM audio tracks (sine stereo-like raw sectors)"
        ]
    }


def write_dvd_iso(path: Path, size_mb: int = 64, seed: int = 20261219) -> dict:
    path = Path(path)
    path.parent.mkdir(parents=True, exist_ok=True)
    total_sectors = max(32, (int(size_mb) * 1024 * 1024) // SECTOR)
    content = MixedContent(seed + 1)
    header = _iso_header("PS2", "TEST-20001")
    with path.open("wb") as f:
        f.write(header)
        buffer = bytearray()
        for _ in range(32, total_sectors):
            buffer += content.next_block(SECTOR)
            if len(buffer) >= (1 << 20):
                f.write(buffer)
                buffer.clear()
        if buffer:
            f.write(buffer)
    return {
        "path": str(path), "kind": "dvd-iso-mixed", "bytes": path.stat().st_size,
        "sha256": sha256(path), "sector_bytes": SECTOR, "minimal_iso9660": True,
        "system": "PS2", "serial": "TEST-20001", "composition": [
            "structured records 20%", "high-entropy 20%", "repeated blocks 20%",
            "low-entropy/zero 10%", "per-sector PCM-like audio 30%"
        ]
    }
