"""Generate disposable archive regression fixtures for DiscForge CHD.

Run from the repository root in an authorized validation phase, for example:
    python BuildTools/Tests/archive_regression.py --output C:/temp/chd-archive-fixtures

The script never touches the repository's game collection. It creates synthetic
fixtures for the SharpCompress 0.50.12 and ZIP CRC32 regression matrix,
including ZIP64, data descriptors, empty/CRC-zero entries, the GHSA-5rmx-wmjg-v3rg
Zip64 negative-size case, unsafe links/traversal and duplicate names. Test the
application against the generated files with the existing --archive-test mode.
"""

from __future__ import annotations

import argparse
import struct
import warnings
import zipfile
import zlib
from pathlib import Path


def write_zip(path: Path, entries: list[tuple[str, bytes]]) -> None:
    with zipfile.ZipFile(path, "w", compression=zipfile.ZIP_DEFLATED) as archive:
        for name, data in entries:
            archive.writestr(name, data)


def write_valid_zip64(path: Path) -> None:
    with zipfile.ZipFile(path, "w", compression=zipfile.ZIP_STORED) as archive:
        with archive.open("zip64.txt", "w", force_zip64=True) as entry:
            entry.write(b"zip64-payload")


def write_corrupt_crc_zip(path: Path) -> None:
    with zipfile.ZipFile(path, "w", compression=zipfile.ZIP_STORED) as archive:
        archive.writestr("crc.txt", b"original")
    data = path.read_bytes().replace(b"original", b"tampered")
    path.write_bytes(data)


def write_truncated_zip(path: Path) -> None:
    with zipfile.ZipFile(path, "w", compression=zipfile.ZIP_DEFLATED) as archive:
        archive.writestr("a.txt", b"payload" * 100)
    data = path.read_bytes()
    path.write_bytes(data[:100])


def write_corrupt_crc_zip64(path: Path) -> None:
    with zipfile.ZipFile(path, "w", compression=zipfile.ZIP_STORED) as archive:
        with archive.open("zip64-crc.txt", "w", force_zip64=True) as entry:
            entry.write(b"original")
    data = path.read_bytes().replace(b"original", b"tampered")
    path.write_bytes(data)


def write_data_descriptor_zip(path: Path, *, corrupt: bool = False) -> None:
    data = b"hello data descriptor"
    name = b"dd.txt"
    crc = zlib.crc32(data) & 0xFFFFFFFF
    if corrupt:
        crc ^= 0xFFFFFFFF
    local = struct.pack("<IHHHHHIIIHH", 0x04034B50, 20, 0x08, 0, 0, 0x21, 0, 0, 0, len(name), 0) + name + data
    descriptor = struct.pack("<IIII", 0x08074B50, crc, len(data), len(data))
    cd_offset = len(local) + len(descriptor)
    central = struct.pack(
        "<IHHHHHHIIIHHHHHII",
        0x02014B50, 20, 20, 0x08, 0, 0, 0x21, crc, len(data), len(data),
        len(name), 0, 0, 0, 0, 0, 0,
    ) + name
    eocd = struct.pack("<IHHHHIIH", 0x06054B50, 0, 0, 1, 1, len(central), cd_offset, 0)
    path.write_bytes(local + descriptor + central + eocd)


def write_symlink_zip(path: Path) -> None:
    with zipfile.ZipFile(path, "w") as archive:
        info = zipfile.ZipInfo("link")
        info.create_system = 3
        info.external_attr = 0o120777 << 16
        archive.writestr(info, "outside.txt")


def write_encrypted_flag_zip(path: Path) -> None:
    write_zip(path, [("secret.txt", b"secret-data")])
    data = bytearray(path.read_bytes())
    local = data.find(b"PK\x03\x04")
    if local >= 0:
        flags = struct.unpack_from("<H", data, local + 6)[0] | 1
        struct.pack_into("<H", data, local + 6, flags)
    central = data.find(b"PK\x01\x02")
    if central >= 0:
        flags = struct.unpack_from("<H", data, central + 8)[0] | 1
        struct.pack_into("<H", data, central + 8, flags)
    path.write_bytes(bytes(data))


def write_traversal_zip(path: Path) -> None:
    with zipfile.ZipFile(path, "w", compression=zipfile.ZIP_DEFLATED) as archive:
        archive.writestr("../outside.txt", b"must be rejected")


def write_duplicate_zip(path: Path) -> None:
    with warnings.catch_warnings():
        warnings.simplefilter("ignore", UserWarning)
        with zipfile.ZipFile(path, "w", compression=zipfile.ZIP_DEFLATED) as archive:
            archive.writestr("same.txt", b"first")
            archive.writestr("same.txt", b"second")


def write_zip64_negative_size(path: Path) -> None:
    """Reproduce the parser state from GHSA-5rmx-wmjg-v3rg.

    The local Zip64 extra field encodes a negative compressed size that rewinds
    the seekable central-directory walk to the same local header. A patched
    SharpCompress (0.50.12+) must finish or reject promptly instead of hanging.
    """
    name = b"a"
    local_header_size = 30 + len(name) + 12
    extra = struct.pack("<HHq", 0x0001, 8, -local_header_size)
    local = struct.pack(
        "<IHHHHHIIIHH",
        0x04034B50, 20, 0, 0, 0, 0x21, 0, 0xFFFFFFFF, 0, len(name), len(extra),
    ) + name + extra
    eocd = struct.pack("<IHHHHIIH", 0x06054B50, 0, 0, 1, 1, 0, 0, 0)
    path.write_bytes(local + eocd)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", required=True, type=Path)
    args = parser.parse_args()
    out = args.output.resolve()
    out.mkdir(parents=True, exist_ok=True)

    write_zip(out / "valid.zip", [("folder/a.txt", b"alpha"), ("folder/b.bin", bytes(range(256)))])
    write_zip(out / "valid-empty.zip", [("empty.txt", b"")])
    write_valid_zip64(out / "zip64-valid.zip")
    write_corrupt_crc_zip(out / "corrupt-crc.zip")
    write_corrupt_crc_zip64(out / "corrupt-crc-zip64.zip")
    write_data_descriptor_zip(out / "data-descriptor.zip")
    write_data_descriptor_zip(out / "corrupt-data-descriptor.zip", corrupt=True)
    write_truncated_zip(out / "truncated.zip")
    write_symlink_zip(out / "symlink.zip")
    write_encrypted_flag_zip(out / "encrypted-flag.zip")
    write_traversal_zip(out / "traversal.zip")
    write_duplicate_zip(out / "duplicate.zip")
    write_zip64_negative_size(out / "zip64-negative-size.zip")
    print(f"Generated {out}")
    print("Expected: valid/empty/ZIP64/data-descriptor extract; corrupt CRC and unsafe archives are rejected;")
    print("zip64-negative-size.zip is rejected or completes without hanging.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
