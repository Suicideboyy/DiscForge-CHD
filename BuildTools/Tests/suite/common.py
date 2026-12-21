"""Shared helpers, fixtures and centralized test runner for DiscForge CHD."""
from __future__ import annotations

import gzip
import hashlib
import io
import json
import os
import shutil
import struct
import subprocess
import sys
import tarfile
import time
import urllib.parse
import urllib.request
import zipfile
from dataclasses import dataclass
from pathlib import Path

CATEGORIES = [
    "unit", "integration", "security", "integrity", "compatibility",
    "conversion", "cpu-selection", "unicode-staging", "packaging", "ui-smoke",
]

PINNED_BINARIES = {
    "chdman-amd-zen3.exe": "a0ad59cbd71828af97172c0779a37a15166f80e0a8d5c0bb1b7d33be93786122",
    "chdman-x64.exe": "284a40208b1f46f5b25d963d5119bb051848baa803aa95fc678e9ec5d2b4dc54",
    "chd-v4.exe": "8e11a69929a8e833f632d1959b1aae1d2cfcc1d9c4c181473bfd7f2ede6458b0",
}
HISTORICAL_V4_SHA = "1aa6a1d48d4232a2e44911562d91096e672ee2c591093c0fe4cd45ed5175a0d7"
AMD_V4_SHA = "25c7311fc70f6e38b319b078daaac7840227687a97e7c174d0a21c55e5e597a0"
MAME_COMMIT = "babdfe4c79c631064c0fa7c25fec135add75ad85"
MAME_ARCHIVE_SHA = "5426aca8d17ebf442e333496874df9cd628410b399ad9210a2b37f31d4bf05a4"
WRAPPER_SOURCE_SHA = "47de891fb3f413388f2a0f958071cb8f4cb5ad5e494e24e0375ac3376ddbf65a"

OFFICIAL_FIXTURES = {
    "Zip.zip64.zip": "63dac9aaffc69672c08c7a9aa52b98753e17277d6d2222a582f1f368f3d708bb",
    "Zip.none.datadescriptors.zip": "afd6571b309152fd781a7f4225245584a33de47f9b60630c5b2e2ecb8eb9aa1c",
    "Rar.rar": "60db161de57dc59aa12e0c45b1b70d78904da3d104e74748972ac38643f12802",
    "Rar.solid.rar": "e7e62f24f22f195d21437be09667c8956837d99ba48d7270090251a8e32babc5",
    "Rar.multi.part01.rar": "6b431db9f9d4ef45b3c4d9a15baf760d3ba1ca8896c7c13c0ba47041c9816cf7",
    "Rar.multi.part02.rar": "8211c7b2389c8c722bae7d535a7b71a5da90495d417e73afc33adc42511f95f6",
    "Rar.multi.part03.rar": "473a598bed36b0371b21a7bde91d2d4af64d2e8ca35d8ddd4a344ca0a76cba04",
    "Rar.multi.part04.rar": "3c692b219e8c33c4eb38881f1d4c5a97e98302e164f0cf17318027de7b17f619",
    "Rar.multi.part05.rar": "49112d1702e61e52608fa3461f273a160159ff1db142f48fa0e9f84445fc46e5",
    "Rar.multi.part06.rar": "1e1dd645b107c6f620672efb1e50dbf03d897df759f79f664dad3b962460251a",
    "Rar.Encrypted.rar": "7cd5ad37adb4c216f8618face8c0f568618adc6cfdfba1b26d1bcda256510064",
    "Rar.malformed_512byte.rar": "7d915245989596f6cd080151fa350b54f0551797c26681639fbd856d6cc16088",
    "7Zip.LZMA.7z": "ca67a51924796568b865cb8fa85b8df0661bd2d4677e508b620c56032e511295",
    "7Zip.solid.1block.7z": "937db2d16cb65d0a5884efb4e3b06361a91d921e73ac1aafa7b2f6beac62f3f8",
    "7Zip.LZMA.Aes.7z": "517331153899be02ec41e03b9095e435701c2af66ae40db21081f0d77440b97a",
    "7Zip.ZSTD.Split.7z.001": "315f6297acc385a66e8411acd4c1277ba9e57f12ba6080732bd6c3a004e8dee5",
    "7Zip.ZSTD.Split.7z.002": "0a56291c146c5529b40740d11e5bdf6dcd0f1cbb5da0b61066df4b7a886c4b60",
    "7Zip.ZSTD.Split.7z.003": "221087399e8a1935e8c0f4afc85144f6707791b62a3308fec7fa29a6ad1a2e16",
    "7Zip.ZSTD.Split.7z.004": "e6b4ae23de08163f44444a17bab471c4393380bce63b2a45633d49d68aa7bb34",
    "7Zip.ZSTD.Split.7z.005": "a445eb4a70ca7499f834e259541f1f9f7bd3aa7cabab558b618ef3a6e8fbe1f7",
    "7Zip.ZSTD.Split.7z.006": "28707ba54fc5ff346069c8fb20918183ec3b705402b1c03e61b4d827a13ee6b0",
    "Tar.tar": "787b8bf8217efd7f71e5367ac4b4673dc23ce805ad1fd93ba8eb8383a4cada77",
    "Tar.tar.gz": "ce260029fc3b57e86d9d1f45f1349124f313ba55ced6da101bcac2b9abd76df5",
    "TarWithSymlink.tar.gz": "2fcc6bf593dc8403a4ba271439cebb0a1025a0a6e5ded79b1b2414aec4de060f",
}
OFFICIAL_BASE_URL = "https://raw.githubusercontent.com/adamhathcock/sharpcompress/0.50.12/tests/TestArchives/Archives/"


class TestBlocked(Exception):
    pass


@dataclass
class TestDef:
    id: str
    category: str
    description: str
    func: object
    timeout: int = 120


TESTS: list[TestDef] = []


def test(test_id: str, category: str, description: str, timeout: int = 120):
    if category not in CATEGORIES:
        raise ValueError(f"unknown category {category}")
    def decorator(func):
        if any(t.id == test_id for t in TESTS):
            raise ValueError(f"duplicate test id {test_id}")
        TESTS.append(TestDef(test_id, category, description, func, timeout))
        return func
    return decorator


def sha256(path: Path) -> str:
    h = hashlib.sha256()
    with Path(path).open("rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def snapshot(root: Path) -> dict:
    result = {}
    if root.exists():
        for p in root.rglob("*"):
            if p.is_file():
                try:
                    st = p.stat()
                    result[str(p.relative_to(root))] = [st.st_size, st.st_mtime_ns]
                except OSError:
                    pass
    return result


class Context:
    def __init__(self, data: dict):
        self.data = data
        self.app = Path(data["app"])
        self.app_root = Path(data["app_root"])
        self.repo = Path(data["repo"])
        self.work = Path(data["work"])
        self.fixtures = Path(data["fixtures"])
        self.synthetic = self.fixtures / "synthetic"
        self.official = self.fixtures / "official"
        self.conv = self.fixtures / "conv"
        self.data_root = Path(data["data_root"])
        self.cache = Path(data["cache"])
        self.out = Path(data["out"])
        self.selection_report = Path(data["selection_report"])
        self.official_cache = Path(data["official_cache"]) if data.get("official_cache") else None
        self.prod_snapshot = data.get("prod_snapshot", {})
        self.prod_dir = Path(data["prod_dir"])
        self.prod_versions = Path(data["prod_versions"])
        self.versions_snapshot = data.get("versions_snapshot", {})

    def env(self, extra: dict | None = None) -> dict:
        env = os.environ.copy()
        env["CHDOPT_DATA_ROOT"] = str(self.data_root)
        env["CHDOPT_TEST_CACHE"] = str(self.cache)
        env["DOTNET_ROOT"] = r"C:\nonexistent-dotnet-root"
        env["DOTNET_MULTILEVEL_LOOKUP"] = "0"
        env.pop("CHDOPT_TEST_FAULT", None)
        if extra:
            env.update(extra)
        return env

    def run_app(self, args: list, timeout: int = 120, env_extra: dict | None = None,
                cwd: Path | None = None) -> subprocess.CompletedProcess:
        cmd = [str(self.app)] + [str(a) for a in args]
        return subprocess.run(cmd, cwd=str(cwd or self.app_root), env=self.env(env_extra),
                              capture_output=True, text=True, encoding="utf-8",
                              errors="replace", timeout=timeout)

    def test_dir(self, test_id: str, fresh: bool = True) -> Path:
        safe = test_id.replace("/", "_").replace("\\", "_").replace(":", "_")
        path = self.work / "results" / safe
        if fresh and path.exists():
            shutil.rmtree(path)
        path.mkdir(parents=True, exist_ok=True)
        return path

    def shared_dir(self, name: str) -> Path:
        path = self.work / "shared" / name
        path.mkdir(parents=True, exist_ok=True)
        return path

    def selected_tool(self, prefer_role: str = "chdman") -> Path | None:
        try:
            report = json.loads(self.selection_report.read_text(encoding="utf-8"))
            actual = report["actual"]
            width = actual["executable"] if prefer_role == "chdman" else "chd-v4.exe"
        except Exception:
            width = "chdman-amd-zen3.exe" if prefer_role == "chdman" else "chd-v4.exe"
        candidates = [p for p in self.cache.rglob(width) if p.is_file()]
        # Prefer a cache directory that has exactly the three pinned binaries (no custom override).
        for p in sorted(candidates, key=lambda x: x.stat().st_mtime, reverse=True):
            names = {q.name for q in p.parent.iterdir() if q.is_file()}
            if names == set(PINNED_BINARIES.keys()) and all(
                    sha256(p.parent / n) == h for n, h in PINNED_BINARIES.items()):
                return p
        return sorted(candidates, key=lambda x: x.stat().st_mtime, reverse=True)[0] if candidates else None

    def pinned_cache_dir(self) -> Path | None:
        tool = self.selected_tool()
        return tool.parent if tool else None


def official_fixture(ctx: Context, name: str) -> Path:
    expected = OFFICIAL_FIXTURES[name]
    target = ctx.official / name
    if target.is_file() and sha256(target) == expected:
        return target
    # Consider supplied cache then default temp cache, else download pinned archive.
    sources = []
    if ctx.official_cache:
        sources.append(ctx.official_cache / name)
    sources.append(Path(os.environ.get("TEMP", str(ctx.work))) / "discforge-suite-fixtures" / "official" / name)
    for src in sources:
        if src.is_file() and sha256(src) == expected:
            shutil.copyfile(src, target)
            return target
    try:
        url = OFFICIAL_BASE_URL + urllib.parse.quote(name)
        data = urllib.request.urlopen(url, timeout=45).read()
        if hashlib.sha256(data).hexdigest() != expected:
            raise TestBlocked(f"official fixture hash mismatch: {name}")
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_bytes(data)
        return target
    except TestBlocked:
        raise
    except Exception as exc:
        raise TestBlocked(f"official fixture unavailable (offline): {name}: {exc}")


def prepare_official(ctx: Context):
    ctx.official.mkdir(parents=True, exist_ok=True)
    for name in OFFICIAL_FIXTURES:
        try:
            official_fixture(ctx, name)
        except TestBlocked:
            pass


def build_iso_bytes(system: str, serial: str) -> bytes:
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
    return bytes(sectors)


def raw_mode2_sector(lba: int, data: bytes) -> bytes:
    sector = bytearray(2352)
    sector[1:11] = b"\xff" * 10
    sector[12:14] = bytes([lba // (75 * 60), (lba // 75) % 60])
    sector[14] = lba % 75
    sector[15] = 2
    sector[24:24 + len(data)] = data
    return bytes(sector)


def write_iso(path: Path, system: str, serial: str):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_bytes(build_iso_bytes(system, serial))


def write_multitrack(base: Path, bin_name: str = "ps1multi.bin", cue_name: str = "ps1multi.cue"):
    base.mkdir(parents=True, exist_ok=True)
    iso = build_iso_bytes("PS1", "SLUS-00001")
    data_sectors = [iso[i * 2048:(i + 1) * 2048] for i in range(32)]
    data_sectors += [b"\x00" * 2048] * (75 - len(data_sectors))
    raw = bytearray()
    for lba, data in enumerate(data_sectors):
        raw += raw_mode2_sector(lba, data)
    for lba in range(75, 80):
        raw += bytes([(lba + i) % 251 for i in range(2352)])
    (base / bin_name).write_bytes(raw)
    (base / cue_name).write_text(
        f'FILE "{bin_name}" BINARY\r\n  TRACK 01 MODE2/2352\r\n    INDEX 01 00:00:00\r\n'
        f'  TRACK 02 AUDIO\r\n    INDEX 01 00:01:00\r\n', encoding="utf-8", newline="")
    return base / cue_name, base / bin_name


def prepare_conv_fixtures(ctx: Context):
    conv = ctx.conv
    for name, system, serial in [
        ("ps1_v5", "PS1", "SLUS-00001"),
        ("ps2_v5", "PS2", "SLUS-20001"),
        ("ps1_v4", "PS1", "SLUS-00001"),
        ("cancel", "PS1", "SLUS-00004"),
        ("stop", "PS1", "SLUS-00002"),
        ("auto", "PS2", "SLUS-20001"),
    ]:
        write_iso(conv / name / "input" / (serial + ".iso"), system, serial)
    write_multitrack(conv / "ps1_multitrack" / "input")
    # Second stop input to exercise stop-after-current leaving one output.
    write_iso(conv / "stop" / "input" / "SLUS-00003.iso", "PS1", "SLUS-00003")
    # Delete-after-success archive (source ISO stays outside input fixture).
    write_iso(conv / "delete" / "source" / "SLUS-00005.iso", "PS1", "SLUS-00005")
    delete_input = conv / "delete" / "input"
    delete_input.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(delete_input / "delete-fixture.zip", "w", compression=zipfile.ZIP_DEFLATED) as z:
        z.write(conv / "delete" / "source" / "SLUS-00005.iso", "SLUS-00005.iso")
    # Corrupt CRC archive used with --delete-test: must fail and preserve archive.
    write_iso(conv / "corrupt_delete" / "source" / "SLUS-00007.iso", "PS1", "SLUS-00007")
    corrupt_input = conv / "corrupt_delete" / "input"
    corrupt_input.mkdir(parents=True, exist_ok=True)
    corrupt_zip = corrupt_input / "corrupt-delete.zip"
    with zipfile.ZipFile(corrupt_zip, "w", compression=zipfile.ZIP_STORED) as z:
        z.write(conv / "corrupt_delete" / "source" / "SLUS-00007.iso", "SLUS-00007.iso")
    raw = corrupt_zip.read_bytes()
    pos = raw.find(b"CD001")
    if pos < 0:
        raise RuntimeError("ISO marker not found in stored archive fixture")
    raw = raw[:pos] + bytes([raw[pos] ^ 0xFF]) + raw[pos + 1:]
    corrupt_zip.write_bytes(raw)
    # Nested tar.gz fixture.
    tgz_input = conv / "tgz_nested" / "input"
    tgz_input.mkdir(parents=True, exist_ok=True)
    iso6 = build_iso_bytes("PS1", "SLUS-00006")
    tar_nested = io.BytesIO()
    with tarfile.open(fileobj=tar_nested, mode="w") as tar:
        ti = tarfile.TarInfo("SLUS-00006.iso")
        ti.size = len(iso6)
        tar.addfile(ti, io.BytesIO(iso6))
    with gzip.GzipFile(filename="bundle.tar", mode="wb",
                       fileobj=(tgz_input / "bundle.tar.gz").open("wb")) as gz:
        gz.write(tar_nested.getvalue())
    # P0.4.2 small conversion fixtures.
    for fname, system, serial in [("ps1.iso", "PS1", "SLUS-00001"), ("ps2.iso", "PS2", "SLUS-20001")]:
        write_iso(ctx.fixtures / "small" / fname, system, serial)
    (ctx.fixtures / "small").mkdir(parents=True, exist_ok=True)


def snapshot_production(ctx: Context) -> tuple[dict, dict]:
    local = Path(os.environ.get("LOCALAPPDATA") or (Path.home() / "AppData/Local"))
    return (snapshot(local / "DiscForge CHD"), snapshot(local / "CHD Optimizer"))


def prepare_work_context(repo: Path, app: Path, work: Path, official_cache: Path | None) -> Context:
    if work.exists():
        shutil.rmtree(work)
    work.mkdir(parents=True)
    for sub in ("data", "cache", "out", "fixtures/synthetic", "fixtures/official", "fixtures/conv"):
        (work / sub).mkdir(parents=True, exist_ok=True)
    # Synthetic archive fixtures (versioned generator).
    subprocess.run([sys.executable, "-B", str(repo / "BuildTools/Tests/archive_regression.py"),
                    "--output", str(work / "fixtures/synthetic")], check=True, timeout=60)
    local = Path(os.environ.get("LOCALAPPDATA") or (Path.home() / "AppData/Local"))
    prod_dir = local / "DiscForge CHD"
    cache_dir = local / "CHD Optimizer"
    prod_versions = repo / "versions/2.7.0"
    ctx = Context({
        "app": str(app), "app_root": str(app.parent), "repo": str(repo), "work": str(work),
        "fixtures": str(work / "fixtures"), "data_root": str(work / "data"),
        "cache": str(work / "cache"), "out": str(work / "out"),
        "selection_report": str(work / "selection.json"),
        "official_cache": str(official_cache) if official_cache else "",
        "prod_dir": str(prod_dir), "prod_versions": str(prod_versions),
        "prod_snapshot": {"user": snapshot(prod_dir), "cache": snapshot(cache_dir)},
        "versions_snapshot": snapshot(prod_versions),
    })
    prepare_official(ctx)
    prepare_conv_fixtures(ctx)
    cp = ctx.run_app(["--tool-selection-test", ctx.selection_report], timeout=120)
    if cp.returncode != 0 or not ctx.selection_report.is_file():
        raise RuntimeError(f"selection self-test setup failed: rc={cp.returncode} {cp.stderr[-400:]}")
    return ctx
