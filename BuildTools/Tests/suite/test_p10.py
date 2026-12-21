"""P1.0 tests: six profiles, real encoder arguments, detection/compat, manual mode,
persistence/first run, log pipeline, cancellation, benchmarks and isolated UI smoke."""
from __future__ import annotations

import hashlib
import json
import os
import shutil
import subprocess
import sys
import zipfile
from pathlib import Path
from suite import common
from suite.isolated_desktop import run_on_isolated_desktop

REPO = common_path = Path(__file__).resolve().parents[3]
CHDMAN = REPO / "fontes/tools/chdman-x64.exe"
WRAPPER = REPO / "fontes/tools/chd-v4.exe"


def _sha(path: Path) -> str:
    return common.sha256(path)


def _self(ctx, case: str, timeout: int = 90) -> dict:
    work = ctx.test_dir("p10_" + case)
    out = work / f"{case}.json"
    cp = ctx.run_app(["--p10-test", case, str(out)], timeout=timeout)
    if not out.is_file():
        raise AssertionError(f"{case}: no report rc={cp.returncode} {(cp.stdout + cp.stderr)[-400:]}")
    data = json.loads(out.read_text(encoding="utf-8"))
    if cp.returncode != 0 or data.get("passed") is not True:
        raise AssertionError(f"{case}: rc={cp.returncode} {data.get('detail')}")
    return data


def _chd_version(path: Path) -> int:
    return int.from_bytes(path.read_bytes()[12:16], "big")


def _chd_info(text: str, key: str) -> int:
    for line in text.splitlines():
        s = line.strip()
        if s.lower().startswith(key.lower() + ":"):
            digits = "".join(ch for ch in s.split(":", 1)[1] if ch.isdigit())
            return int(digits) if digits else 0
    return 0


def _verify(ctx, chd: Path) -> tuple[int, str]:
    cp = subprocess.run([str(CHDMAN), "verify", "-i", str(chd)],
                        capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=120)
    info = subprocess.run([str(CHDMAN), "info", "-i", str(chd)],
                          capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=60)
    if cp.returncode != 0:
        raise AssertionError(f"chdman verify failed {chd}: {cp.stdout[-200:]} {cp.stderr[-200:]}")
    return cp.returncode, info.stdout


def _make_dvd_chd(base: Path, name: str = "dvd.chd") -> tuple[Path, Path]:
    base.mkdir(parents=True, exist_ok=True)
    iso = base / "ps2dvd.iso"
    iso.write_bytes(common.build_iso_bytes("PS2", "SLUS-20001"))
    chd = base / name
    cp = subprocess.run([str(CHDMAN), "createdvd", "-i", str(iso), "-o", str(chd),
                         "-hs", "2048", "-c", "zstd", "-np", "2"],
                        capture_output=True, text=True, timeout=120)
    if cp.returncode != 0 or not chd.is_file():
        raise AssertionError(f"DVD CHD fixture failed: {cp.stderr[-300:]}")
    return chd, iso


def _profile_convert(ctx, name: str, profile_id: str, system: str = "PS1",
                     input_chd: Path | None = None):
    work = ctx.test_dir("p10_conv_" + name)
    inp = work / "input"
    out = work / "output"
    inp.mkdir(parents=True, exist_ok=True)
    out.mkdir(parents=True, exist_ok=True)
    if input_chd is not None:
        src = inp / input_chd.name
        shutil.copyfile(input_chd, src)
        target = src
    else:
        serial = "SLUS-00001" if system == "PS1" else "SLUS-20001"
        target = inp / f"{serial}.iso"
        common.write_iso(target, system, serial)
    before = _sha(target)
    cp = ctx.run_app(["--profile-test", str(target), str(out), profile_id], timeout=180)
    log_path = inp / "app-test.log"
    log = log_path.read_text(encoding="utf-8", errors="replace") if log_path.is_file() else ""
    chds = sorted(out.glob("*.chd"))
    if cp.returncode != 0 or len(chds) != 1:
        raise AssertionError(f"{name}: rc={cp.returncode} chds={len(chds)} log={log[-600:]}")
    if _sha(target) != before:
        raise AssertionError(f"{name}: original input changed")
    return chds[0], log, before


def _smoke(ctx, data_root: Path, report_path: Path, timeout: int = 220) -> dict:
    data_root.mkdir(parents=True, exist_ok=True)
    report_path.parent.mkdir(parents=True, exist_ok=True)
    if report_path.exists():
        report_path.unlink()
    rc = run_on_isolated_desktop(ctx.app, ["--ui-smoke", str(report_path)],
                                 cwd=ctx.app_root,
                                 env=ctx.env({"CHDOPT_DATA_ROOT": str(data_root)}),
                                 timeout=timeout)
    text = report_path.read_text(encoding="utf-8", errors="replace") if report_path.is_file() else ""
    if not text or text.startswith("FAILURE:"):
        raise AssertionError(f"UI smoke failed rc={rc}: {text[:1200]}")
    values = {}
    for line in text.splitlines():
        if "=" in line:
            key, value = line.split("=", 1)
            values[key.strip()] = value.strip()
    values["_rc"] = rc
    values["_text"] = text
    return values


# ---- Unit / self-test coverage ----

@common.test("p10_profiles_catalog_exact", "unit", "Six centralized profiles expose exact command/version/codecs/hunk/threads/verify", 90)
def profiles_catalog(ctx):
    data = _self(ctx, "profiles")
    profiles = {p["id"]: p for p in data["profiles"]}
    if len(profiles) != 6 or set(profiles) != {
        "ps1-performance", "ps1-smallest", "ps2-performance", "ps2-smallest", "legacy-v4", "manual"
    }:
        raise AssertionError(f"profile ids={list(profiles)}")
    def variant(pid, media):
        p = profiles[pid]
        return p.get("effectiveDvd" if media == "dvd" else "effectiveCd")
    p1 = variant("ps1-performance", "cd")
    if (p1["command"], p1["chdVersion"], p1["codecs"], p1["hunk"], p1["threadsAuto"], p1["verify"]) != (
            "createcd", 5, "cdzs", 19584, True, True):
        raise AssertionError(f"p1={p1}")
    p2 = variant("ps1-smallest", "cd")
    if (p2["command"], p2["chdVersion"], p2["codecs"], p2["hunk"], p2["verify"]) != (
            "createcd", 5, "cdlz,cdzs,cdzl,cdfl", 19584, True):
        raise AssertionError(f"p2={p2}")
    p3c, p3d = variant("ps2-performance", "cd"), variant("ps2-performance", "dvd")
    if (p3c["command"], p3c["chdVersion"], p3c["codecs"], p3c["hunk"]) != ("createcd", 5, "cdzs", 19584):
        raise AssertionError(f"p3cd={p3c}")
    if (p3d["command"], p3d["chdVersion"], p3d["codecs"], p3d["hunk"]) != ("createdvd", 5, "zstd", 4096):
        raise AssertionError(f"p3dvd={p3d}")
    p4c, p4d = variant("ps2-smallest", "cd"), variant("ps2-smallest", "dvd")
    if (p4c["command"], p4c["chdVersion"], p4c["codecs"], p4c["hunk"]) != (
            "createcd", 5, "cdlz,cdzs,cdzl,cdfl", 19584):
        raise AssertionError(f"p4cd={p4c}")
    if (p4d["command"], p4d["chdVersion"], p4d["codecs"], p4d["hunk"]) != (
            "createdvd", 5, "lzma,zstd,zlib,flac", 4096):
        raise AssertionError(f"p4dvd={p4d}")
    p5c, p5d = variant("legacy-v4", "cd"), variant("legacy-v4", "dvd")
    if not (p5c["chdVersion"] == 4 and p5c["usesWrapper"] and p5c["verify"]
            and p5d["chdVersion"] == 4 and p5d["usesWrapper"] and p5d["verify"]):
        raise AssertionError(f"p5={p5c}/{p5d}")
    if profiles["legacy-v4"]["legacyWarning"] is not True:
        raise AssertionError("legacy warning missing")
    if profiles["manual"]["manual"] is not True or profiles["manual"].get("cd") is not None:
        raise AssertionError("manual profile invalid")
    # No fictitious compression-level slider/field is exposed.
    text = json.dumps(data).lower()
    if "compressionlevel" in text or "compression_level" in text or "level1" in text:
        raise AssertionError("fictitious compression level field found")
    return "6 profiles exact; real args and verification"


@common.test("p10_manual_mode_validation", "unit", "Manual mode validates platform/media/version/codecs/hunk/threads and v4 wrapper rules", 90)
def manual_validation(ctx):
    return _self(ctx, "manual")["detail"]


@common.test("p10_profile_persistence_atomic_migration", "unit", "Preferences round-trip profile/manual/visual state, migrate legacy and report missing paths", 90)
def prefs_persistence(ctx):
    return _self(ctx, "profile_persistence")["detail"]


@common.test("p10_first_run_empty_paths_delete_off", "unit", "Fresh install has empty origin/destination, deletion off and safe manual defaults", 90)
def first_run(ctx):
    return _self(ctx, "first_run")["detail"]


@common.test("p10_log_pipeline_complete_bounded", "unit", "Log timestamps/severity/filter/export, bounded visual ring and complete file log", 90)
def log_pipeline(ctx):
    data = _self(ctx, "log_pipeline")
    path = Path(data.get("file", ""))
    if not path.is_file() or not path.read_text(encoding="utf-8").strip():
        raise AssertionError("complete log file missing")
    return data["detail"]


@common.test("p10_profile_compatibility_matrix", "unit", "PS1/PS2/CD/DVD/manual/legacy profile compatibility and suggestions", 90)
def compat_matrix(ctx):
    return _self(ctx, "compat")["detail"]


@common.test("p10_tool_stdout_stderr_capture", "unit", "External converter stdout/stderr are captured and forwarded to the operational log", 90)
def tool_streams(ctx):
    return _self(ctx, "tool_streams")["detail"]


@common.test("p10_media_detection_capacity_edges", "unit", "PS1 always CD; PS2 2048 images use grounded CD capacity boundary; raw MODE2 is CD", 60)
def media_detection(ctx):
    return _self(ctx, "media_detection")["detail"]


# ---- Content detection and compatibility ----

@common.test("p10_queue_detection_cd_dvd", "integration", "Queue analysis detects PS1/PS2 and CD/DVD by content independent of extension", 120)
def queue_detection(ctx):
    work = ctx.test_dir("p10_queue_detection")
    q = work / "queue"
    q.mkdir(parents=True)
    # ISO content renamed to .bin and .img: system/media must follow content, not extension.
    (q / "ps1game.bin").write_bytes(common.build_iso_bytes("PS1", "SLUS-00001"))
    (q / "ps2game.img").write_bytes(common.build_iso_bytes("PS2", "SLUS-20001"))
    # Multi-track CUE/BIN should be one CUE item, referenced BIN not duplicated.
    common.write_multitrack(q, "ps1multi.bin", "ps1multi.cue")
    # Archive is listed as archive/unknown until processing.
    with zipfile.ZipFile(q / "bundle.zip", "w") as z:
        z.writestr("readme.txt", "fixture")
    # Corrupt archive and corrupt CHD headers must be flagged invalid before conversion.
    (q / "broken.zip").write_bytes(b"PK\x03\x04" + b"broken-archive")
    (q / "broken.chd").write_bytes(b"not-a-chd-file")
    # Invalid CUE with missing referenced track.
    (q / "bad.cue").write_text('FILE "missing.bin" BINARY\r\n  TRACK 01 MODE2/2352\r\n    INDEX 01 00:00:00\r\n',
                               encoding="ascii", newline="")
    # PS2 DVD CHD fixture proves DVD is detected by CHD content/metadata.
    dvd, _ = _make_dvd_chd(work / "dvd-fixture")
    shutil.copyfile(dvd, q / "dvdgame.chd")
    out = work / "queue.json"
    cp = ctx.run_app(["--queue-test", str(q), str(out)], timeout=120)
    if cp.returncode != 0 or not out.is_file():
        raise AssertionError(f"queue-test rc={cp.returncode} {cp.stderr[-300:]}")
    data = json.loads(out.read_text(encoding="utf-8"))
    by_name = {i["name"]: i for i in data["items"]}
    if by_name.get("ps1game.bin", {}).get("system") != "PS1" or by_name["ps1game.bin"]["media"] != "CD":
        raise AssertionError(f"ps1 bin detection failed: {by_name.get('ps1game.bin')}")
    if by_name.get("ps2game.img", {}).get("system") != "PS2" or by_name["ps2game.img"]["media"] != "CD":
        raise AssertionError(f"ps2 img must be PS2 CD not DVD: {by_name.get('ps2game.img')}")
    cue = by_name.get("ps1multi.cue")
    if not cue or cue["system"] != "PS1" or cue["media"] != "CD" or cue["format"] != "CUE/BIN" or not cue["valid"]:
        raise AssertionError(f"cue detection failed: {cue}")
    if "ps1multi.bin" in by_name:
        raise AssertionError("referenced CUE track duplicated in queue")
    dvd_item = by_name.get("dvdgame.chd")
    if not dvd_item or dvd_item["media"] != "DVD" or not dvd_item["valid"] or dvd_item["format"] != "CHD v5":
        raise AssertionError(f"CHD DVD detection failed: {dvd_item}")
    bad = by_name.get("bad.cue")
    if not bad or bad["valid"] is not False:
        raise AssertionError(f"invalid CUE not flagged: {bad}")
    archive = by_name.get("bundle.zip")
    if not archive or archive["kind"] != "Archive" or not archive["valid"]:
        raise AssertionError(f"archive item missing: {archive}")
    broken = by_name.get("broken.zip")
    if not broken or broken["valid"] is not False:
        raise AssertionError(f"corrupt archive not flagged invalid: {broken}")
    broken_chd = by_name.get("broken.chd")
    if not broken_chd or broken_chd["valid"] is not False:
        raise AssertionError(f"corrupt CHD not flagged invalid: {broken_chd}")
    return f"detected {data['count']} items; PS2 img=CD, CHD DVD=DVD, invalid cue/archive/CHD flagged"


@common.test("p10_queue_compat_profile_manual", "integration", "Profile/queue incompatibilities detected before processing with recommendations", 120)
def queue_compat(ctx):
    work = ctx.test_dir("p10_queue_compat")
    mixed = work / "mixed"
    common.write_iso(mixed / "SLUS-00001.iso", "PS1", "SLUS-00001")
    common.write_iso(mixed / "SLUS-20001.iso", "PS2", "SLUS-20001")
    def run(profile):
        out = work / f"{profile}.json"
        cp = ctx.run_app(["--queue-test", str(mixed), str(out), profile], timeout=90)
        if cp.returncode != 0 or not out.is_file():
            raise AssertionError(f"queue-test {profile} failed rc={cp.returncode}")
        return json.loads(out.read_text(encoding="utf-8"))
    ps1 = run("ps1-performance")
    if not ps1["compatibility"]["blocked"] or ps1["compatibility"]["code"] != "ps1-profile-mismatch" \
            or ps1["compatibility"]["recommendationId"] != "manual":
        raise AssertionError(f"ps1 profile mixed compat={ps1['compatibility']}")
    ps2 = run("ps2-performance")
    if not ps2["compatibility"]["blocked"] or ps2["compatibility"]["code"] != "ps2-profile-mismatch" \
            or ps2["compatibility"]["recommendationId"] != "manual":
        raise AssertionError(f"ps2 profile mixed compat={ps2['compatibility']}")
    manual = run("manual")
    if manual["compatibility"]["blocked"]:
        raise AssertionError("manual auto should accept mixed batch")
    if manual["suggestedProfile"] != "manual":
        raise AssertionError(f"mixed suggestion={manual['suggestedProfile']}")
    legacy = run("legacy-v4")
    if legacy["compatibility"]["blocked"]:
        raise AssertionError("legacy v4 should accept mixed CD/DVD batch")
    # Single-platform folders make the correct profiles compatible.
    ps1_only = work / "ps1only"
    common.write_iso(ps1_only / "SLUS-00001.iso", "PS1", "SLUS-00001")
    out = work / "ps1only.json"
    cp = ctx.run_app(["--queue-test", str(ps1_only), str(out), "ps1-performance"], timeout=90)
    data = json.loads(out.read_text(encoding="utf-8"))
    if data["compatibility"]["blocked"] or data["suggestedProfile"] != "ps1-performance":
        raise AssertionError(f"single PS1 compat={data}")
    return "mixed PS1/PS2 blocked with profile recommendation; manual auto and legacy accepted"


# ---- Real encoder arguments and conversions ----

@common.test("p10_real_profiles_ps1_ps2_cd", "conversion", "PS1/PS2 CD profiles use exact real chdman -c/-hs/-np arguments and verify", 240)
def real_profiles_cd(ctx):
    chd, log, _ = _profile_convert(ctx, "ps1perf", "ps1-performance", "PS1")
    if _chd_version(chd) != 5:
        raise AssertionError("ps1-performance not v5")
    _, info = _verify(ctx, chd)
    for token in ("Encoder: chdman createcd", "-hs 19584", "-c cdzs", "-np "):
        if token not in log:
            raise AssertionError(f"ps1-performance log missing '{token}': {log[-500:]}")
    if _chd_info(info, "Hunk Size") not in (0, 19584):
        raise AssertionError(f"ps1-performance hunk reported={_chd_info(info, 'Hunk Size')}")

    chd, log, _ = _profile_convert(ctx, "ps1small", "ps1-smallest", "PS1")
    _verify(ctx, chd)
    for token in ("Encoder: chdman createcd", "-hs 19584", "-c cdlz,cdzs,cdzl,cdfl"):
        if token not in log:
            raise AssertionError(f"ps1-smallest log missing '{token}'")

    chd, log, _ = _profile_convert(ctx, "ps2perf_cd", "ps2-performance", "PS2")
    _verify(ctx, chd)
    for token in ("Encoder: chdman createcd", "-hs 19584", "-c cdzs"):
        if token not in log:
            raise AssertionError(f"ps2-performance CD log missing '{token}'")

    chd, log, _ = _profile_convert(ctx, "ps2small_cd", "ps2-smallest", "PS2")
    _verify(ctx, chd)
    for token in ("Encoder: chdman createcd", "-hs 19584", "-c cdlz,cdzs,cdzl,cdfl"):
        if token not in log:
            raise AssertionError(f"ps2-smallest CD log missing '{token}'")

    # Explicit file queue produces both verified outputs without scanning unrelated files.
    work = ctx.test_dir("p10_queue_convert")
    inp = work / "input"
    out = work / "out"
    common.write_iso(inp / "A.iso", "PS1", "SLUS-00001")
    common.write_iso(inp / "B.iso", "PS1", "SLUS-00002")
    (inp / "ignored.txt").write_text("not a game", encoding="utf-8")
    cp = ctx.run_app(["--run-queue-test", str(out), "ps1-performance",
                      str(inp / "A.iso"), str(inp / "B.iso")], timeout=180)
    chds = sorted(out.glob("*.chd")) if out.is_dir() else []
    if cp.returncode != 0 or len(chds) != 2:
        raise AssertionError(f"explicit queue rc={cp.returncode} chds={len(chds)}")
    for chd in chds:
        _verify(ctx, chd)
    log = (out / "run-queue.log").read_text(encoding="utf-8", errors="replace") if (out / "run-queue.log").is_file() else ""
    if "A.iso" not in log or "B.iso" not in log or "ignored.txt" in log:
        raise AssertionError("explicit queue processed wrong files")
    return "PS1/PS2 performance/smallest CD args exact, verified; explicit queue verified"


@common.test("p10_real_profiles_ps2_dvd_legacy", "conversion", "PS2 DVD profiles and legacy v4 wrapper use exact args, hunks, versions and verify", 240)
def real_profiles_dvd_legacy(ctx):
    base = ctx.test_dir("p10_dvd_fixtures")
    dvd_chd, _ = _make_dvd_chd(base / "fixture")
    chd, log, _ = _profile_convert(ctx, "ps2perf_dvd", "ps2-performance", input_chd=dvd_chd)
    if _chd_version(chd) != 5:
        raise AssertionError("ps2-performance DVD not v5")
    _verify(ctx, chd)
    for token in ("Encoder: chdman createdvd", "-hs 4096", "-c zstd"):
        if token not in log:
            raise AssertionError(f"ps2-performance DVD log missing '{token}'")
    chd, log, _ = _profile_convert(ctx, "ps2small_dvd", "ps2-smallest", input_chd=dvd_chd)
    _verify(ctx, chd)
    for token in ("Encoder: chdman createdvd", "-hs 4096", "-c lzma,zstd,zlib,flac"):
        if token not in log:
            raise AssertionError(f"ps2-smallest DVD log missing '{token}'")

    # Legacy CD: real v4 wrapper outputs CHD v4 with wrapper hunks/codecs and verify.
    chd, log, _ = _profile_convert(ctx, "legacy_cd", "legacy-v4", "PS1")
    if _chd_version(chd) != 4:
        raise AssertionError("legacy CD output is not CHD v4")
    _verify(ctx, chd)
    for token in ("Encoder: chdman createcd", "-hs 9792", "-c cdzl", "Converting to CHD v4"):
        if token not in log:
            raise AssertionError(f"legacy CD log missing '{token}': {log[-600:]}")
    # Legacy DVD via CHD input.
    chd, log, _ = _profile_convert(ctx, "legacy_dvd", "legacy-v4", input_chd=dvd_chd)
    if _chd_version(chd) != 4:
        raise AssertionError("legacy DVD output is not CHD v4")
    _verify(ctx, chd)
    for token in ("Encoder: chdman createdvd", "-hs 2048", "-c zlib", "Converting to CHD v4"):
        if token not in log:
            raise AssertionError(f"legacy DVD log missing '{token}': {log[-600:]}")
    return "PS2 DVD performance/smallest and legacy v4 CD/DVD args/version/verify OK"


@common.test("p10_manual_real_conversion_and_restrictions", "conversion", "Manual mode enforces supported options and performs real v5/v4 conversions", 240)
def manual_real(ctx):
    work = ctx.test_dir("p10_manual_real")
    inp = work / "input"
    out = work / "output"
    common.write_iso(inp / "SLUS-00001.iso", "PS1", "SLUS-00001")
    before = _sha(inp / "SLUS-00001.iso")
    settings = work / "manual.json"
    settings.write_text(json.dumps({
        "platform": "PS1", "media": "Auto", "version": "v5",
        "cdCodecs": "cdlz", "dvdCodecs": "zstd", "cdHunk": 2448, "dvdHunk": 4096,
        "threadsAuto": False, "threads": 2
    }), encoding="utf-8")
    cp = ctx.run_app(["--manual-test", str(inp), str(out), str(settings)], timeout=180)
    chds = sorted(out.glob("*.chd")) if out.is_dir() else []
    if cp.returncode != 0 or len(chds) != 1:
        log = (inp / "manual-test.log").read_text(encoding="utf-8", errors="replace") if (inp / "manual-test.log").is_file() else ""
        raise AssertionError(f"manual v5 failed rc={cp.returncode} chds={len(chds)} {log[-500:]}")
    _verify(ctx, chds[0])
    log = (inp / "manual-test.log").read_text(encoding="utf-8", errors="replace")
    for token in ("Encoder: chdman createcd", "-hs 2448", "-c cdlz", "-np 2"):
        if token not in log:
            raise AssertionError(f"manual log missing '{token}'")
    if _sha(inp / "SLUS-00001.iso") != before:
        raise AssertionError("manual conversion changed original")

    # Invalid manual values are rejected before conversion.
    invalid_dir = work / "invalid"
    invalid_out = work / "invalid-out"
    common.write_iso(invalid_dir / "SLUS-00001.iso", "PS1", "SLUS-00001")
    bad = work / "bad.json"
    bad.write_text(json.dumps({
        "platform": "PS2", "media": "Auto", "version": "v5",
        "cdCodecs": "cdzs", "dvdCodecs": "zstd", "cdHunk": 2449, "dvdHunk": 4096,
        "threadsAuto": True, "threads": 2
    }), encoding="utf-8")
    cp = ctx.run_app(["--manual-test", str(invalid_dir), str(invalid_out), str(bad)], timeout=60)
    leftover = list(invalid_out.glob("*.chd")) if invalid_out.exists() else []
    if cp.returncode != 3 or leftover:
        raise AssertionError(f"invalid manual hunk not rejected rc={cp.returncode} chds={len(leftover)}")
    marker = (invalid_dir / "manual-test.log").read_text(encoding="utf-8", errors="replace") if (invalid_dir / "manual-test.log").is_file() else ""
    if "MANUAL_ERROR" not in marker:
        raise AssertionError("invalid manual explanation missing")

    # Manual v4 uses the real wrapper (fixed DEFLATE / 9792 / 2048) and verifies.
    v4_dir = work / "v4"
    v4_out = work / "v4-out"
    common.write_iso(v4_dir / "SLUS-00001.iso", "PS1", "SLUS-00001")
    v4 = work / "v4.json"
    v4.write_text(json.dumps({
        "platform": "Auto", "media": "Auto", "version": "v4",
        "cdCodecs": "bad", "dvdCodecs": "bad", "cdHunk": 9999, "dvdHunk": 9999,
        "threadsAuto": True, "threads": 1
    }), encoding="utf-8")
    cp = ctx.run_app(["--manual-test", str(v4_dir), str(v4_out), str(v4)], timeout=180)
    chds = sorted(v4_out.glob("*.chd")) if v4_out.is_dir() else []
    if cp.returncode != 0 or len(chds) != 1:
        raise AssertionError(f"manual v4 failed rc={cp.returncode} chds={len(chds)}")
    if _chd_version(chds[0]) != 4:
        raise AssertionError("manual v4 output not version 4")
    _verify(ctx, chds[0])
    v4log = (v4_dir / "manual-test.log").read_text(encoding="utf-8", errors="replace")
    if "Encoder: chdman createcd" not in v4log or "-hs 9792" not in v4log or "-c cdzl" not in v4log:
        raise AssertionError("manual v4 did not use wrapper-compatible encoder args")

    # Manual DVD override of an ambiguous small PS2 2048 ISO uses the DVD encoder for real.
    # P1.2: no local game catalog/cache is seeded; local identification stays authoritative.
    override_dir = work / "override"
    override_out = work / "override-out"
    common.write_iso(override_dir / "SLUS-20001.iso", "PS2", "SLUS-20001")
    override = work / "override.json"
    override.write_text(json.dumps({
        "platform": "PS2", "media": "DVD", "version": "v5",
        "cdCodecs": "cdzs", "dvdCodecs": "zstd", "cdHunk": 19584, "dvdHunk": 4096,
        "threadsAuto": True, "threads": 1
    }), encoding="utf-8")
    cp = ctx.run_app(["--manual-test", str(override_dir), str(override_out), str(override)], timeout=180)
    chds = sorted(override_out.glob("*.chd")) if override_out.is_dir() else []
    if cp.returncode != 0 or len(chds) != 1:
        raise AssertionError(f"manual media override conversion failed rc={cp.returncode} chds={len(chds)}")
    _verify(ctx, chds[0])
    olog = (override_dir / "manual-test.log").read_text(encoding="utf-8", errors="replace")
    if "Encoder: chdman createdvd" not in olog or "-hs 4096" not in olog or "-c zstd" not in olog:
        raise AssertionError("manual media override did not use DVD encoder args")
    if "Seeded Catalog Hit" in olog or "Compressing: SLUS-20001" not in olog:
        raise AssertionError("local identification/title was not preserved without a local catalog")

    # Manual media override mismatch is rejected before publishing outputs.
    dvd_base = work / "dvd"
    dvd_chd, _ = _make_dvd_chd(dvd_base)
    mismatch_in = work / "mismatch"
    mismatch_in.mkdir(parents=True)
    copied = mismatch_in / dvd_chd.name
    shutil.copyfile(dvd_chd, copied)
    before_dvd = _sha(copied)
    mismatch_out = work / "mismatch-out"
    mm = work / "mismatch.json"
    mm.write_text(json.dumps({
        "platform": "PS2", "media": "CD", "version": "v5",
        "cdCodecs": "cdzs", "dvdCodecs": "zstd", "cdHunk": 19584, "dvdHunk": 4096,
        "threadsAuto": True, "threads": 1
    }), encoding="utf-8")
    cp = ctx.run_app(["--manual-test", str(mismatch_in), str(mismatch_out), str(mm)], timeout=120)
    leftover = list(mismatch_out.glob("*.chd")) if mismatch_out.exists() else []
    if cp.returncode == 0 or leftover:
        raise AssertionError(f"manual media mismatch was not rejected rc={cp.returncode} chds={len(leftover)}")
    if _sha(copied) != before_dvd:
        raise AssertionError("mismatch changed original CHD")
    return "manual v5/v4 conversions exact; invalid hunk and media mismatch rejected; originals preserved"


@common.test("p10_chd_catalog_hit_preserves_media", "conversion", "CHD metadata media/title preserved with manual mismatch rejected (no local catalog)", 180)
def chd_catalog_hit(ctx):
    work = ctx.test_dir("p10_chd_catalog")
    dvd_chd, _ = _make_dvd_chd(work / "fixture")
    inp = work / "input"
    out = work / "out"
    inp.mkdir(parents=True)
    copied = inp / "dvd.chd"
    shutil.copyfile(dvd_chd, copied)
    cp = ctx.run_app(["--profile-test", str(copied), str(out), "ps2-performance"], timeout=180)
    log = (inp / "app-test.log").read_text(encoding="utf-8", errors="replace") if (inp / "app-test.log").is_file() else ""
    chds = sorted(out.glob("*.chd"))
    if cp.returncode != 0 or len(chds) != 1:
        raise AssertionError(f"CHD conversion failed rc={cp.returncode} chds={len(chds)} {log[-400:]}")
    _verify(ctx, chds[0])
    if "Encoder: chdman createdvd" not in log or "Compressing: dvd" not in log:
        raise AssertionError("CHD metadata media/title was not preserved")
    # Fixed CHD type must still reject a conflicting manual media override.
    mm = work / "mismatch.json"
    mm.write_text(json.dumps({
        "platform": "PS2", "media": "CD", "version": "v5",
        "cdCodecs": "cdzs", "dvdCodecs": "zstd", "cdHunk": 19584, "dvdHunk": 4096,
        "threadsAuto": True, "threads": 1
    }), encoding="utf-8")
    mm_out = work / "mm-out"
    cp2 = ctx.run_app(["--manual-test", str(inp), str(mm_out), str(mm)], timeout=120)
    leftover = list(mm_out.glob("*.chd")) if mm_out.exists() else []
    if cp2.returncode == 0 or leftover:
        raise AssertionError(f"CHD mismatch override not rejected rc={cp2.returncode} chds={len(leftover)}")
    if _sha(copied) != _sha(dvd_chd):
        raise AssertionError("CHD input was modified")
    return "CHD metadata keeps DVD/createdvd/title; conflicting Manual CD rejected"


@common.test("p10_explicit_cue_queue_canonical", "conversion", "Explicit CUE+BIN selection canonicalizes queue and converts once", 200)
def explicit_cue_queue(ctx):
    work = ctx.test_dir("p10_explicit_cue")
    src = work / "src"
    cue, binp = common.write_multitrack(src)
    out_json = work / "files.json"
    cp = ctx.run_app(["--queue-files-test", str(out_json), str(cue), str(binp)], timeout=90)
    if cp.returncode != 0 or not out_json.is_file():
        raise AssertionError(f"queue-files-test failed rc={cp.returncode} {cp.stderr[-300:]}")
    data = json.loads(out_json.read_text(encoding="utf-8"))
    names = [i["name"] for i in data["items"]]
    canonical = data.get("canonical", [])
    if (names != ["ps1multi.cue"] or len(canonical) != 1
            or not os.path.samefile(cue, canonical[0])):
        raise AssertionError(f"explicit CUE+BIN not canonicalized: items={names} canonical={canonical}")
    out_dir = work / "output"
    cp = ctx.run_app(["--run-queue-test", str(out_dir), "ps1-performance", str(cue), str(binp)], timeout=180)
    chds = sorted(out_dir.glob("*.chd")) if out_dir.is_dir() else []
    if cp.returncode != 0 or len(chds) != 1:
        log = (out_dir / "run-queue.log").read_text(encoding="utf-8", errors="replace") if (out_dir / "run-queue.log").is_file() else ""
        raise AssertionError(f"explicit CUE+BIN conversion failed rc={cp.returncode} chds={len(chds)} {log[-500:]}")
    _verify(ctx, chds[0])
    log = (out_dir / "run-queue.log").read_text(encoding="utf-8", errors="replace")
    if "Entrada 1 / 1" not in log or "Entrada 2" in log:
        raise AssertionError("explicit CUE+BIN converted duplicate entry")
    return "explicit CUE+BIN produces one canonical item and one verified CHD"


@common.test("p10_cancel_preserves_original", "security", "Cancellation returns 2, removes temporaries and preserves original", 150)
def cancel_profile(ctx):
    work = ctx.test_dir("p10_cancel")
    inp = work / "input"
    out = work / "output"
    common.write_iso(inp / "SLUS-00001.iso", "PS1", "SLUS-00001")
    before = _sha(inp / "SLUS-00001.iso")
    cp = ctx.run_app(["--cancel-test", str(inp), str(out), "PS1"], timeout=120)
    chds = list(out.glob("*.chd")) if out.exists() else []
    if cp.returncode != 2 or chds:
        raise AssertionError(f"cancel rc={cp.returncode} chds={len(chds)}")
    if _sha(inp / "SLUS-00001.iso") != before:
        raise AssertionError("cancel changed original")
    temp_dir = inp / "temp"
    leftovers = [p.name for p in temp_dir.iterdir() if p.name.startswith("native-")] if temp_dir.exists() else []
    if leftovers:
        raise AssertionError(f"cancel left temporary workspaces: {leftovers}")
    log = (inp / "app-test.log").read_text(encoding="utf-8", errors="replace") if (inp / "app-test.log").is_file() else ""
    if "cancel" not in log.lower() and "cancelad" not in log.lower():
        raise AssertionError("cancel not recorded in log")
    return "cancel rc=2, no output, original preserved, temporaries cleaned"


@common.test("p10_benchmarks_real_profiles", "conversion", "Real-tool synthetic benchmarks cover six profiles, metrics and alternate hunks", 300)
def profile_benchmarks(ctx):
    work = ctx.test_dir("p10_bench")
    out = work / "bench.json"
    cp = subprocess.run([sys.executable, "-B", str(REPO / "BuildTools/Tests/bench_profiles.py"),
                         "--app", str(ctx.app), "--out", str(out), "--quick"],
                        capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=280)
    if cp.returncode != 0 or not out.is_file():
        raise AssertionError(f"benchmark failed rc={cp.returncode} {cp.stdout[-300:]} {cp.stderr[-500:]}")
    data = json.loads(out.read_text(encoding="utf-8"))
    if data.get("allIntegrity") is not True:
        raise AssertionError("benchmark integrity failure")
    variants = data.get("variants", [])
    ids = {v["profileId"] for v in variants}
    expected_ids = {"ps1-performance", "ps1-smallest", "ps2-performance", "ps2-smallest", "legacy-v4", "manual"}
    if ids != expected_ids or len(variants) != 10:
        raise AssertionError(f"benchmark variants ids={ids} count={len(variants)}")
    for v in variants:
        median = v.get("median", {})
        for key in ("encode_seconds", "verify_seconds", "extract_seconds", "final_bytes",
                    "compression_ratio", "size_reduction_percent", "cpu_total_seconds",
                    "peak_working_set_mb"):
            if key not in median:
                raise AssertionError(f"variant {v['profileId']}/{v['media']} missing metric {key}")
        if v["median"]["final_bytes"] <= 0 or v["median"]["peak_working_set_mb"] <= 0:
            raise AssertionError(f"invalid metrics in {v['profileId']}")
        if not v.get("integrity"):
            raise AssertionError(f"variant integrity false {v['profileId']}")
        for sample in v.get("samples", []):
            if sample.get("cpu_user_seconds", 0) + sample.get("cpu_kernel_seconds", 0) < 0:
                raise AssertionError("negative CPU metric")
    alternates = data.get("alternateHunks", [])
    if len(alternates) != 3:
        raise AssertionError(f"alternate hunk evaluation count={len(alternates)}")
    expected_hunks = {("ps1-smallest", "cd"): 19584, ("ps2-smallest", "cd"): 19584,
                      ("ps2-smallest", "dvd"): 4096}
    for alt in alternates:
        if alt["selectedHunk"] <= 0 or not alt.get("decision") or len(alt.get("rows", [])) < 2:
            raise AssertionError(f"invalid alternate hunk record: {alt}")
        expected = expected_hunks.get((alt["profileId"], alt["media"]))
        if expected is not None and alt["selectedHunk"] != expected:
            raise AssertionError(f"smallest profile hunk changed without safe evidence: {alt}")
        if not ("kept" in alt["decision"].lower() or "changed" in alt["decision"].lower()):
            raise AssertionError(f"alternate decision missing: {alt['decision']}")
    env = data["environment"]
    if env.get("parallelism") != 1 or env.get("priority") != "BELOW_NORMAL_PRIORITY_CLASS":
        raise AssertionError(f"resource limits not recorded: {env}")
    if env.get("threads_used") != env.get("logical_cpus"):
        raise AssertionError("automatic threads not recorded")
    return f"benchmarks 10 variants/6 profiles, 3 alternate-hunk evaluations, integrity OK, runs={env['runs_per_variant']}"


# ---- Isolated-desktop UI tests ----

@common.test("p10_ui_fresh_restore_missing_paths", "ui-smoke", "First run empty paths, restored paths/profile/manual state and missing path notice", 600)
def ui_fresh_restore(ctx):
    work = ctx.test_dir("p10_ui_restore")
    data = work / "data"
    r1 = _smoke(ctx, data, work / "fresh.txt")
    if r1.get("FreshInstall") != "OK" or r1.get("Persistence") != "OK":
        raise AssertionError(f"first run state wrong: {r1.get('_text')[:600]}")
    if r1.get("RestoredInput") != "" or r1.get("RestoredOutput") != "" or r1.get("RestoredProfile") != "":
        raise AssertionError("fresh install restored example/personal paths")
    if r1.get("StartupAutoRestore") != "Disabled":
        raise AssertionError(f"fresh install started auto restore: {r1.get('StartupAutoRestore')}")
    if r1.get("StartupQueueCount") != "0" or r1.get("RunningAtStartup") != "false":
        raise AssertionError("fresh install auto-enqueued/started")
    if r1.get("DeletedDefaultOff") != "true" or r1.get("MissingPaths") != "0":
        raise AssertionError("fresh install safety defaults wrong")
    if r1.get("MaximizedStartup") != "OK":
        raise AssertionError("startup not maximized")
    prefs_path = data / "DiscForge CHD" / "preferences.json"
    if not prefs_path.is_file():
        raise AssertionError("preferences not persisted")
    prefs = json.loads(prefs_path.read_text(encoding="utf-8"))
    if prefs.get("Input") != r1.get("PersistedInput") or prefs.get("Output") != r1.get("PersistedOutput"):
        raise AssertionError("persisted paths mismatch")
    if prefs.get("Profile") != "ps1-smallest" or prefs.get("DeleteOriginal") is not False:
        raise AssertionError(f"persisted profile/delete mismatch: {prefs.get('Profile')}/{prefs.get('DeleteOriginal')}")
    if prefs.get("SchemaVersion") != 2 or not prefs.get("ManualCdHunk"):
        raise AssertionError("persisted schema/manual state missing")

    r2 = _smoke(ctx, data, work / "restored.txt")
    if r2.get("StartupHadPreferences") != "true" or r2.get("FreshInstall") != "Existing":
        raise AssertionError("second run did not detect existing preferences")
    if (r2.get("RestoredInput") != r1.get("PersistedInput")
            or r2.get("RestoredOutput") != r1.get("PersistedOutput")
            or r2.get("RestoredProfile") != r1.get("PersistedProfile")):
        raise AssertionError(f"paths/profile not restored: {r2.get('RestoredInput')} / {r2.get('RestoredProfile')}")
    if r2.get("RestoredManual") != r1.get("PersistedManual"):
        raise AssertionError(f"manual settings not restored: {r2.get('RestoredManual')} != {r1.get('PersistedManual')}")
    if r2.get("StartupAutoRestore") != "OK" or int(r2.get("StartupQueueCount", "0")) != 2:
        raise AssertionError(f"restored valid folder queue not auto-loaded: {r2.get('StartupAutoRestore')}/{r2.get('StartupQueueCount')}")
    if r2.get("RunningAtStartup") != "false":
        raise AssertionError("restored launch auto-started conversion")

    # Missing persisted paths are reported, remain absent and do not auto-queue/start.
    data_missing = work / "data-missing"
    (data_missing / "DiscForge CHD").mkdir(parents=True)
    prefs_source = data / "DiscForge CHD" / "preferences.json"
    missing_prefs = data_missing / "DiscForge CHD" / "preferences.json"
    shutil.copyfile(prefs_source, missing_prefs)
    mp = json.loads(missing_prefs.read_text(encoding="utf-8"))
    gone_in = work / "gone-input"
    gone_out = work / "gone-output"
    mp["Input"] = str(gone_in)
    mp["Output"] = str(gone_out)
    missing_prefs.write_text(json.dumps(mp), encoding="utf-8")
    r3 = _smoke(ctx, data_missing, work / "missing.txt")
    if r3.get("MissingPaths") != "2" or r3.get("PathNoticeOpen") != "true":
        raise AssertionError(f"missing paths not reported: {r3.get('MissingPaths')}/{r3.get('PathNoticeOpen')}")
    if r3.get("RestoredInput") != str(gone_in) or r3.get("RestoredOutput") != str(gone_out):
        raise AssertionError("missing persisted paths not shown as restored for correction")
    if r3.get("StartupAutoRestore") != "Disabled" or r3.get("StartupQueueCount") != "0" or r3.get("RunningAtStartup") != "false":
        raise AssertionError("missing paths triggered auto queue/start")
    if gone_in.exists() or gone_out.exists():
        raise AssertionError("app auto-created missing persisted paths")
    return "fresh empty/delete-off, restore paths/profile/manual, missing paths reported without auto-queue/start"


@common.test("p10_ui_responsive_log_accessibility_i18n", "ui-smoke", "Maximized responsive UI at required sizes/DPI, log panel, accessibility, EN/PT, screenshots", 300)
def ui_responsive(ctx):
    work = ctx.test_dir("p10_ui_responsive")
    data = work / "data"
    r = _smoke(ctx, data, work / "report.txt")
    for key in ("WinUI3", "Navigation", "TitleBar", "Shell", "Maximized layout", "MaximizedStartup",
                "CHD v4 warning", "Progress/Timer", "Speed", "Tool settings", "HighContrastTokens",
                "HighContrastMapping", "PaletteContrast", "HighContrastSimulated", "HeaderReflow",
                "LogBurst", "LogMaximize", "LogAdaptive", "LogDedupe", "LogAutoScrollNoLoss",
                "ProcessingHorizontal", "CoverProportional", "GameFactsMapping", "Startup language",
                "Accessibility", "Reflow after language", "Profiles", "LogPanel", "LogFilter",
                "LogExport", "QueuePanel", "GameFacts", "Responsive", "Persistence"):
        if r.get(key) not in ("OK", "on"):
            raise AssertionError(f"{key} not OK: {r.get(key)}")
    if r.get("Telemetry") != "OK":
        raise AssertionError(f"Telemetry status: {r.get('Telemetry')}")
    if r.get("WebView2") != "Not used (native charts)":
        raise AssertionError(f"WebView2 status should document native replacement: {r.get('WebView2')}")
    if int(r.get("TelemetryHistory", "0") or 0) < 1:
        raise AssertionError("No native telemetry history in smoke")
    if r.get("Mica") not in ("OK", "fallback"):
        raise AssertionError(f"Mica={r.get('Mica')}")
    size_expect = {
        "Size1280x720": "mode=2", "Size1366x768": "mode=2", "Size1920x1080": "mode=3",
        "Size2560x1440": "mode=3", "Size900x900": "mode=1", "Size620x900": "mode=0",
    }
    for key, fragment in size_expect.items():
        if fragment not in r.get(key, ""):
            raise AssertionError(f"{key}={r.get(key)} expected {fragment}")
    if "Size4K" not in r or not r.get("Size4K"):
        raise AssertionError("Size4K evidence missing")
    if r.get("Simulated4K") != "3" or r.get("SimulatedUltraWide") != "3":
        raise AssertionError("4K/ultrawide simulation evidence missing")
    if "RealSizes=" not in r.get("_text", "") or "SimulatedSizes=" not in r.get("_text", ""):
        raise AssertionError("Real vs simulated size labels missing")
    if "LogMaximizeDetail=" not in r.get("_text", "") or "LogHeights=" not in r.get("_text", ""):
        raise AssertionError("Log maximize/adaptive detail missing")
    if "CoverDetail=" not in r.get("_text", ""):
        raise AssertionError("Cover proportion detail missing")
    for key, expected in {"DPI100": "3", "DPI125": "2", "DPI150": "2", "DPI200": "1"}.items():
        if r.get(key) != expected:
            raise AssertionError(f"{key}={r.get(key)} expected {expected}")
    suffixes = [
        ".png", ".maximized.png", ".maximized-restored.png", ".1280x720.png", ".1280x720-log.png",
        ".1366x768.png", ".1920x1080.png", ".2560x1440.png", ".4k-simulated.png", ".dpi125.png",
        ".dpi150.png", ".dpi200.png", ".narrow.png", ".minimal.png", ".minimal-ptbr.png", ".manual.png",
        ".settings.png", ".about.png", ".telemetry.png", ".highcontrast-simulated.png", ".log-maximized.png"
    ]
    for suffix in suffixes:
        shot = work / f"report.txt{suffix}"
        if not shot.is_file() or shot.stat().st_size < 500:
            raise AssertionError(f"missing/empty screenshot {shot.name}")
    return f"responsive sizes/DPI/ultrawide, log maximize/adaptive/dedupe/autoscroll, native telemetry, {len(suffixes)} screenshots OK"
