"""P0.5 CHD v4 wrapper candidates, benchmark decision and integrated generic wrapper tests."""
from __future__ import annotations

import json
import subprocess
from pathlib import Path
from suite import common


def _candidate_dir(ctx) -> Path:
    return ctx.repo / "versions/DEV/chd-v4-candidates"


@common.test("p05_wrapper_candidates_built", "compatibility", "P0.5 wrapper AMD/current candidates exist with recorded hashes", 30)
def candidates(ctx):
    d = _candidate_dir(ctx)
    amd = d / "chd-v4-amd-zen3.exe"
    cur = d / "current-wrapper.exe"
    if not amd.is_file() or not cur.is_file():
        raise common.TestBlocked("local ignored P0.5 candidate artifacts are not present")
    if common.sha256(amd) != common.AMD_V4_SHA:
        raise AssertionError(f"AMD wrapper hash mismatch {common.sha256(amd)}")
    if common.sha256(cur) != common.HISTORICAL_V4_SHA:
        raise AssertionError(f"historical wrapper hash mismatch {common.sha256(cur)}")
    return f"amd={amd.stat().st_size} historical={cur.stat().st_size}"


@common.test("p05_wrapper_candidate_benchmark_report", "compatibility", "Wrapper benchmark report has >=5 runs, integrity and decision evidence", 30)
def bench_report(ctx):
    report = _candidate_dir(ctx) / "wrapper-benchmark.json"
    if not report.is_file():
        raise common.TestBlocked("local wrapper benchmark report absent")
    data = json.loads(report.read_text(encoding="utf-8"))
    if data.get("runs", 0) < 5:
        raise AssertionError("fewer than 5 runs")
    summary = data.get("summary", {})
    for label in ("current", "amd-zen3", "x64"):
        for media in ("cd", "dvd", "multitrack"):
            item = summary.get(label, {}).get(media)
            if not item or item.get("integrity") is not True:
                raise AssertionError(f"missing/failed benchmark {label}/{media}")
            if item.get("executable_bytes", 0) <= 0 or item.get("chd_bytes", 0) <= 0:
                raise AssertionError(f"invalid sizes {label}/{media}")
    x64 = summary["x64"]["cd"]["executable_bytes"]
    amd = summary["amd-zen3"]["cd"]["executable_bytes"]
    if x64 >= amd:
        raise AssertionError("expected generic wrapper to be smaller than AMD candidate")
    return f"runs={data['runs']} x64={x64} amd={amd}"


@common.test("p05_wrapper_candidate_decisions_documented", "compatibility", "Generic wrapper integrated; AMD candidate not integrated with decision documented", 30)
def decisions(ctx):
    if (ctx.repo / "fontes/tools/chd-v4-x64.exe").exists():
        raise AssertionError("unexpected duplicate wrapper x64 file in fontes/tools")
    if not (ctx.repo / "fontes/tools/chd-v4.exe").is_file():
        raise AssertionError("fontes/tools/chd-v4.exe missing")
    readme = (ctx.repo / "BuildTools/ChdV4/README.md").read_text(encoding="utf-8")
    if "Not integrated" not in readme or "8e11a69929a8e833f632d1959b1aae1d2cfcc1d9c4c181473bfd7f2ede6458b0" not in readme:
        raise AssertionError("wrapper README missing integration decision/hash")
    comp = json.loads((ctx.repo / "fontes/licenses/COMPONENTS.json").read_text(encoding="utf-8"))
    wrapper = next(c for c in comp["components"] if c["id"] == "chd-v4-wrapper")
    if wrapper.get("sha256") != common.PINNED_BINARIES["chd-v4.exe"]:
        raise AssertionError("COMPONENTS.json wrapper hash mismatch")
    if not wrapper.get("candidateAmdZen3", {}).get("benchmarkDecision"):
        raise AssertionError("COMPONENTS.json lacks AMD decision")
    return "generic integrated; AMD not integrated (documented)"


@common.test("p05_wrapper_integrated_hash_and_resources", "integrity", "Integrated generic wrapper matches pinned hash and embedded resource set", 30)
def integrated_hash(ctx):
    path = ctx.repo / "fontes/tools/chd-v4.exe"
    if common.sha256(path) != common.PINNED_BINARIES["chd-v4.exe"]:
        raise AssertionError(f"repo wrapper hash {common.sha256(path)}")
    selection = json.loads(ctx.selection_report.read_text(encoding="utf-8"))
    resources = selection["actual"].get("embedded_resources", [])
    if "chd-v4.exe" not in resources or "chdman.exe" in resources:
        raise AssertionError(f"resources={resources}")
    tool = ctx.selected_tool("v4")
    if not tool or common.sha256(tool) != common.PINNED_BINARIES["chd-v4.exe"]:
        raise AssertionError("staged generic wrapper hash mismatch")
    if (ctx.repo / "fontes/tools/chd-v4-amd-zen3.exe").exists():
        raise AssertionError("redundant AMD wrapper in distribution tools")
    return f"bytes={path.stat().st_size} resources={resources}"


@common.test("p05_wrapper_source_unchanged_and_build_profiles", "compatibility", "Wrapper source hash matches recorded source and build script has both profiles", 30)
def source_profile(ctx):
    main = ctx.repo / "BuildTools/ChdV4/main.cpp"
    if common.sha256(main) != common.WRAPPER_SOURCE_SHA:
        raise AssertionError("wrapper source hash changed without provenance update")
    build = (ctx.repo / "BuildTools/ChdV4/build.ps1").read_text(encoding="utf-8")
    if "ValidateSet('amd-zen3', 'x64')" not in build or "-march=$march" not in build or "-flto=auto" not in build:
        raise AssertionError("build.ps1 missing profiles/LTO flags")
    if "a5da980" not in (ctx.repo / "BuildTools/ChdV4/README.md").read_text(encoding="utf-8"):
        raise AssertionError("historical a5da980 reference missing")
    return "main.cpp unchanged; profiles amd-zen3/x64"


@common.test("p05_wrapper_no_zen3_guard_simulation", "compatibility", "Wrapper compatibility has no Zen 3 requirement across simulated x64 CPUs", 30)
def no_zen3_guard(ctx):
    report = json.loads(ctx.selection_report.read_text(encoding="utf-8"))
    for c in report["simulated"]:
        if c["name"] in ("non_x64_generic", "amd_zen3_compatible"):
            continue
        if c.get("v4_compatible") is not True:
            raise AssertionError(f"{c['name']} v4_compatible={c.get('v4_compatible')}")
    text = (ctx.repo / "fontes/Infrastructure/ChdmanSelector.cs").read_text(encoding="utf-8")
    section = text[text.index("public static CompatibilityResult EvaluateChdV4"):]
    section = section[:section.index("public static ChdmanSelection SelectChdman")]
    if "MissingZen3Features" in section or "OsAvxStateAvailable" in section or "Zen 3 optimized" in section:
        raise AssertionError("old Zen 3 wrapper gate still present in EvaluateChdV4")
    return "generic x64 wrapper compatible; no Zen 3 gate"


def _create_v5(ctx, work: Path, name: str, kind: str, input_path: Path, hunk: str, codecs: str) -> Path:
    chdman = ctx.repo / "fontes/tools/chdman-x64.exe"
    out = work / f"{name}.chd"
    cp = subprocess.run([str(chdman), "createcd" if kind == "cd" else "createdvd",
                         "-i", str(input_path), "-o", str(out), "-hs", hunk, "-c", codecs, "-np", "8"],
                        capture_output=True, text=True, timeout=120)
    if cp.returncode != 0 or not out.is_file():
        raise AssertionError(f"v5 fixture creation failed {name}: {cp.returncode} {cp.stderr[-300:]}")
    return out


def _verify_v4(ctx, work: Path, v5: Path, v4: Path, media: str, original: Path):
    chdman = ctx.repo / "fontes/tools/chdman-x64.exe"
    if int.from_bytes(v4.read_bytes()[12:16], "big") != 4:
        raise AssertionError("output is not CHD v4")
    cp = subprocess.run([str(chdman), "verify", "-i", str(v4)], capture_output=True, text=True, timeout=120)
    if cp.returncode != 0:
        raise AssertionError(f"chdman verify failed: {cp.returncode}")
    def info(path, key):
        out = subprocess.run([str(chdman), "info", "-i", str(path)], capture_output=True, text=True, timeout=60).stdout
        for line in out.splitlines():
            if line.strip().lower().startswith(key.lower() + ":"):
                return line.split(":", 1)[1].strip()
        return ""
    if info(v4, "Logical size") != info(v5, "Logical size") or info(v4, "Data SHA1") != info(v5, "Data SHA1"):
        raise AssertionError("logical size or data SHA1 changed")
    # Metadata tags preserved (CD/multi-track CHT2; DVD metadata is verified by info/verify).
    meta_checks = [("CHT2", 0), ("CHT2", 1)] if media == "multitrack" else ([("CHT2", 0)] if media == "cd" else [])
    for tag, idx in meta_checks:
        a, b = work / f"{media}-{tag}-{idx}-v5.bin", work / f"{media}-{tag}-{idx}-v4.bin"
        cp1 = subprocess.run([str(chdman), "dumpmeta", "-i", str(v5), "-t", tag, "-ix", str(idx), "-o", str(a), "-f"],
                             capture_output=True, timeout=30)
        cp2 = subprocess.run([str(chdman), "dumpmeta", "-i", str(v4), "-t", tag, "-ix", str(idx), "-o", str(b), "-f"],
                             capture_output=True, timeout=30)
        if cp1.returncode != 0 or cp2.returncode != 0 or a.read_bytes() != b.read_bytes():
            raise AssertionError(f"metadata {tag}[{idx}] not preserved")
    if media == "dvd":
        out = work / "dvd-v4-extract.iso"
        cp = subprocess.run([str(chdman), "extractdvd", "-i", str(v4), "-o", str(out)], capture_output=True, timeout=120)
        if cp.returncode != 0 or common.sha256(out) != common.sha256(original):
            raise AssertionError("DVD extraction hash mismatch")
    else:
        cue, binp = work / f"{media}-v4.cue", work / f"{media}-v4.bin"
        cp = subprocess.run([str(chdman), "extractcd", "-i", str(v4), "-o", str(cue), "-ob", str(binp)],
                            capture_output=True, timeout=120)
        if cp.returncode != 0 or common.sha256(binp) != common.sha256(original):
            raise AssertionError("CD extraction hash mismatch")


@common.test("p05_wrapper_integrated_cd_dvd_multitrack_metadata_verify", "compatibility", "Integrated generic wrapper converts CD/DVD/multi-track v5 to v4 with metadata/hash/verify", 180)
def integrated_conversion(ctx):
    wrapper = ctx.repo / "fontes/tools/chd-v4.exe"
    work = ctx.test_dir("p05_wrapper_conversion")
    fx = ctx.fixtures / "small"
    # CD raw + CUE
    cd_dir = work / "cd"
    cd_dir.mkdir()
    bin_path = cd_dir / "cd.bin"
    raw = bytearray()
    for lba in range(80):
        raw += common.raw_mode2_sector(lba, (f"WRAPPER-TEST-{lba:04d}-".encode() * 128)[:2048])
    bin_path.write_bytes(raw)
    cue = cd_dir / "cd.cue"
    cue.write_text('FILE "cd.bin" BINARY\r\n  TRACK 01 MODE2/2352\r\n    INDEX 01 00:00:00\r\n', encoding="ascii", newline="")
    # DVD ISO
    dvd = work / "dvd.iso"
    dvd.write_bytes(common.build_iso_bytes("PS2", "SLUS-20001"))
    # multi-track
    mult_dir = work / "multi"
    mc, mb = common.write_multitrack(mult_dir)
    for media, kind, input_path, original, hunk, codecs in [
        ("cd", "cd", cue, bin_path, "2448", "cdlz,cdzs,cdzl,cdfl"),
        ("dvd", "dvd", dvd, dvd, "2048", "lzma,zstd,zlib,flac"),
        ("multitrack", "cd", mc, mb, "2448", "cdlz,cdzs,cdzl,cdfl"),
    ]:
        v5 = _create_v5(ctx, work, media, kind, input_path, hunk, codecs)
        v4 = work / f"{media}-v4.chd"
        cp = subprocess.run([str(wrapper), str(v5), str(v4)], capture_output=True, text=True, timeout=120)
        if cp.returncode != 0 or not v4.is_file():
            raise AssertionError(f"wrapper {media} failed rc={cp.returncode} {cp.stderr[-300:]}")
        _verify_v4(ctx, work, v5, v4, media, original)
    return "CD/DVD/multi-track converted, metadata/hash/verify OK"
