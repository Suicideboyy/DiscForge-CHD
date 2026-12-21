"""Versioned 49 P0.4.2 CHDman/CPU-selection/Unicode-staging tests (P0.5 generic wrapper updated)."""
from __future__ import annotations

import json
import os
import shutil
import subprocess
from pathlib import Path
from suite import common


def _selection_report(ctx):
    if not ctx.selection_report.is_file():
        raise AssertionError("selection report missing")
    return json.loads(ctx.selection_report.read_text(encoding="utf-8"))


def _case(ctx, name):
    for c in _selection_report(ctx).get("simulated", []):
        if c["name"] == name:
            return c
    raise AssertionError(f"simulated case missing: {name}")


def _actual(ctx):
    return _selection_report(ctx)["actual"]


def _case_test(test_id, name, expectations):
    def runner(ctx):
        c = _case(ctx, name)
        for key, expected in expectations.items():
            if c.get(key) != expected:
                raise AssertionError(f"{name}.{key}={c.get(key)!r} expected {expected!r}")
        if c.get("error"):
            raise AssertionError(f"{name} error={c.get('error')}")
        return f"{name} selected={c.get('selected')} v4={c.get('v4_compatible')}"
    common.test(test_id, "cpu-selection", f"Simulated selection case {name}", 30)(runner)


@common.test("p042_selection_self_test_exit", "cpu-selection", "Tool selection self-test exits 0", 90)
def self_test_exit(ctx):
    out = ctx.test_dir("p042_self_test_exit") / "selection.json"
    cp = ctx.run_app(["--tool-selection-test", out], timeout=90)
    if cp.returncode != 0 or not out.is_file():
        raise AssertionError(f"rc={cp.returncode}")
    data = json.loads(out.read_text(encoding="utf-8"))
    if data.get("passed") is not True:
        raise AssertionError("self-test passed=false")
    return "rc=0 passed=true"


@common.test("p042_selection_self_test_passed", "cpu-selection", "Selection self-test report passed=true", 30)
def self_test_passed(ctx):
    data = _selection_report(ctx)
    if data.get("passed") is not True:
        raise AssertionError("passed != true")
    return f"cases={len(data.get('simulated', []))}"


_case_test("p042_selection_amd_zen3_compatible", "amd_zen3_compatible",
           {"selected": "AMD Zen 3", "compatible": True, "fallback_used": False, "v4_compatible": True})
_case_test("p042_selection_amd_incompatible_family", "amd_incompatible_family",
           {"selected": "Generic x64", "compatible": False, "fallback_used": False, "v4_compatible": True})
_case_test("p042_selection_amd_unverified_model", "amd_unverified_model_generic_chdman_wrapper_features_ok",
           {"selected": "Generic x64", "compatible": False, "fallback_used": False, "v4_compatible": True})
_case_test("p042_selection_intel_generic", "intel_generic",
           {"selected": "Generic x64", "compatible": False, "fallback_used": False, "v4_compatible": True})
_case_test("p042_selection_unknown_vendor_generic", "unknown_vendor_generic",
           {"selected": "Generic x64", "compatible": False, "fallback_used": False, "v4_compatible": True})
_case_test("p042_selection_missing_avx2_generic", "missing_avx2_generic",
           {"selected": "Generic x64", "compatible": False, "fallback_used": False, "v4_compatible": True})
_case_test("p042_selection_os_avx_state_disabled_generic", "os_avx_state_disabled_generic",
           {"selected": "Generic x64", "compatible": False, "fallback_used": False, "v4_compatible": True})
_case_test("p042_selection_non_x64_generic", "non_x64_generic",
           {"selected": "Generic x64", "compatible": False, "fallback_used": False, "v4_compatible": False})
_case_test("p042_selection_optimized_startup_failure_fallback", "optimized_startup_failure_fallback",
           {"selected": "Generic x64", "compatible": True, "fallback_used": True, "v4_compatible": True})
_case_test("p042_selection_generic_startup_failure_error", "generic_startup_failure_error",
           {"selected": "Error", "compatible": False, "fallback_used": False, "v4_compatible": True})
_case_test("p042_selection_custom_override_preserved", "custom_override_preserved",
           {"selected": "Custom", "compatible": True, "v4_compatible": True})


@common.test("p042_selection_fallback_reason_recorded", "cpu-selection", "Optimized startup failure fallback detail recorded", 30)
def fallback_reason(ctx):
    c = _case(ctx, "optimized_startup_failure_fallback")
    if "simulated illegal instruction" not in c.get("fallback_detail", "") or "startup validation failed" not in c.get("reason", ""):
        raise AssertionError("fallback reason/detail missing")
    return c.get("fallback_detail", "")


@common.test("p042_selection_missing_feature_and_wrapper_reason", "cpu-selection", "Missing feature list and generic wrapper x64 compatibility recorded", 30)
def missing_feature(ctx):
    c = _case(ctx, "missing_avx2_generic")
    missing = c.get("cpu", {}).get("missing_features", [])
    if "Avx2" not in missing or "Generic x64 CHD v4 wrapper" not in c.get("v4_reason", ""):
        raise AssertionError(f"missing={missing} v4={c.get('v4_reason')}")
    return f"missing={missing}"


@common.test("p042_selection_intel_wrapper_compatible", "cpu-selection", "Intel CPU falls back to generic chdman and supports generic x64 wrapper", 30)
def intel_wrapper(ctx):
    c = _case(ctx, "intel_generic")
    if c.get("selected") != "Generic x64" or c.get("v4_compatible") is not True:
        raise AssertionError(f"intel selected={c.get('selected')} v4={c.get('v4_compatible')}")
    return c.get("v4_reason", "")


@common.test("p042_selection_embedded_resources", "integrity", "Embedded resources include both chdman variants and generic v4 wrapper; no old chdman.exe", 30)
def embedded_resources(ctx):
    resources = _actual(ctx).get("embedded_resources", [])
    if not all(r in resources for r in common.PINNED_BINARIES) or "chdman.exe" in resources:
        raise AssertionError(f"resources={resources}")
    return str(resources)


@common.test("p042_selection_actual_staging_complete", "cpu-selection", "Actual staging complete with MAME 0.289 commit and selected executable", 30)
def actual_staging(ctx):
    a = _actual(ctx)
    if a.get("staged_binaries_exist") is not True or a.get("version") != "0.289" or a.get("commit") != common.MAME_COMMIT:
        raise AssertionError(f"actual={a}")
    return f"selected={a.get('selected')} exe={a.get('executable')}"


@common.test("p042_selection_actual_ryzen_7_5700x_amd_selected", "cpu-selection", "Real Ryzen 7 5700X selects AMD Zen 3 without fallback", 30)
def actual_ryzen(ctx):
    a = _actual(ctx)
    cpu = a.get("cpu", {})
    if not (cpu.get("vendor") == "AuthenticAMD" and cpu.get("family") == 25 and cpu.get("model") == 33):
        raise common.TestBlocked("host is not the documented Ryzen 7 5700X test host")
    if a.get("selected") != "AMD Zen 3" or a.get("fallback_used") is not False:
        raise AssertionError(f"selected={a.get('selected')} fallback={a.get('fallback_used')}")
    return f"selected={a.get('selected')} fallback=False cpu={cpu.get('brand')}"


@common.test("p042_integrity_staged_cache_variants", "integrity", "Staged cache contains exactly pinned chdman variants and generic wrapper", 30)
def staged_cache(ctx):
    cache_dir = ctx.pinned_cache_dir()
    if not cache_dir:
        raise AssertionError("pinned cache dir missing")
    names = sorted(p.name for p in cache_dir.iterdir() if p.is_file())
    if names != sorted(common.PINNED_BINARIES):
        raise AssertionError(f"files={names}")
    for n, h in common.PINNED_BINARIES.items():
        if common.sha256(cache_dir / n) != h:
            raise AssertionError(f"hash mismatch {n}")
    return str(cache_dir)


@common.test("p042_integrity_stale_cache_replaced_and_rehashed", "integrity", "Corrupted staged cache is replaced and rehashed on next staging", 90)
def stale_cache(ctx):
    cache_dir = ctx.pinned_cache_dir()
    if not cache_dir:
        raise AssertionError("pinned cache dir missing")
    corrupt = cache_dir / "chdman-x64.exe"
    original = corrupt.read_bytes()
    try:
        corrupt.write_bytes(b"corrupted-for-suite-test")
        out = ctx.test_dir("p042_stale_cache") / "selection.json"
        cp = ctx.run_app(["--tool-selection-test", out], timeout=90)
        data = json.loads(out.read_text(encoding="utf-8"))
        if cp.returncode != 0 or data.get("passed") is not True or common.sha256(corrupt) != common.PINNED_BINARIES["chdman-x64.exe"]:
            raise AssertionError("cache repair failed")
    finally:
        if corrupt.exists() and common.sha256(corrupt) != common.PINNED_BINARIES["chdman-x64.exe"]:
            corrupt.write_bytes(original)
    return "cache repaired and rehashed"


@common.test("p042_integrity_repo_bundled_files", "integrity", "fontes/tools has pinned chdman variants + generic wrapper and no old executable", 30)
def repo_bundled(ctx):
    tools = ctx.repo / "fontes/tools"
    names = sorted(p.name for p in tools.iterdir() if p.is_file())
    if names != sorted(common.PINNED_BINARIES):
        raise AssertionError(f"files={names}")
    for n, h in common.PINNED_BINARIES.items():
        if common.sha256(tools / n) != h:
            raise AssertionError(f"hash mismatch {n}")
    return str(names)


@common.test("p042_paths_no_8_3_dependency", "unicode-staging", "Staging implementation has no 8.3 short-path dependency", 30)
def no_83(ctx):
    src = (ctx.repo / "fontes/Infrastructure/ToolStaging.cs").read_text(encoding="utf-8")
    if "GetShortPathName" in src or "short path" in src.lower():
        raise AssertionError("short-path dependency found")
    return "no short-path API call"


@common.test("p042_selection_custom_tools_override", "cpu-selection", "Custom chdman override stages custom executable", 90)
def custom_override(ctx):
    candidate = ctx.repo / "versions/DEV/chdman-candidates/chdman-x64.exe"
    if not candidate.is_file():
        candidate = ctx.repo / "fontes/tools/chdman-x64.exe"
    cp = ctx.run_app(["--tools-test", candidate], timeout=90)
    expected = common.sha256(candidate)
    found = any(p.name == "chdman-custom.exe" and common.sha256(p) == expected for p in ctx.cache.rglob("chdman-custom.exe"))
    if cp.returncode != 0 or not found:
        raise AssertionError(f"rc={cp.returncode} custom_staged={found}")
    return "custom executable staged and probed"


def _verify_extract_ascii(ctx, chd: Path, ascii_dir: Path, extract_kind: str | None = None,
                          original: Path | None = None) -> tuple[bool, Path | None]:
    ascii_dir.mkdir(parents=True, exist_ok=True)
    tmp = ascii_dir / "check.chd"
    shutil.copyfile(chd, tmp)
    tool = ctx.selected_tool("chdman")
    if not tool:
        raise AssertionError("selected chdman not staged")
    cp = subprocess.run([str(tool), "verify", "-i", str(tmp)], capture_output=True, timeout=90)
    if cp.returncode != 0:
        return False, None
    if extract_kind == "cd" and original:
        out_cue, out_bin = ascii_dir / "out.cue", ascii_dir / "out.bin"
        cp = subprocess.run([str(tool), "extractcd", "-i", str(tmp), "-o", str(out_cue), "-ob", str(out_bin)],
                            capture_output=True, timeout=90)
        return cp.returncode == 0 and out_bin.exists() and common.sha256(out_bin) == common.sha256(original), out_cue
    if extract_kind == "dvd" and original:
        out = ascii_dir / "out.iso"
        cp = subprocess.run([str(tool), "extractdvd", "-i", str(tmp), "-o", str(out)],
                            capture_output=True, timeout=90)
        return cp.returncode == 0 and out.exists() and common.sha256(out) == common.sha256(original), out
    return True, None


def _unicode_conversion(ctx, key: str, rel: str, fixture: str, mode: str = "--run-test",
                        platform: str = "PS1", expected_version: int = 5, extract_cd: bool = True):
    base = ctx.shared_dir("p042") / key
    marker = base / "marker.json"
    if marker.is_file():
        data = json.loads(marker.read_text(encoding="utf-8"))
        if data.get("ok"):
            return data
    if base.exists():
        shutil.rmtree(base)
    inp = base / "input" / rel
    out = base / "output" / rel
    inp.mkdir(parents=True)
    out.mkdir(parents=True)
    if fixture == "multitrack":
        cue, bin_path = common.write_multitrack(inp, "Disco ção 日本語 🚀.bin", "Disco ção 日本語 🚀.cue")
        original = bin_path
        extract_kind = "cd"
    else:
        iso = inp / fixture
        shutil.copyfile(ctx.fixtures / "small" / fixture, iso)
        original = iso
        extract_kind = "cd" if extract_cd else None
    before = common.sha256(original)
    cp = ctx.run_app([mode, inp, out, platform], timeout=180)
    chds = sorted(out.glob("*.chd"))
    ok = cp.returncode == 0 and len(chds) == 1
    detail = f"rc={cp.returncode} chds={len(chds)}"
    verify_ok = False
    extract_ok = False
    cue_text = ""
    if ok:
        ver = int.from_bytes(chds[0].read_bytes()[12:16], "big")
        ok = ver == expected_version
        detail += f" version={ver} size={chds[0].stat().st_size}"
        verify_ok, cue_path = _verify_extract_ascii(ctx, chds[0], base / "ascii-check", extract_kind, original)
        extract_ok = verify_ok
        if cue_path and cue_path.exists():
            cue_text = cue_path.read_text(encoding="utf-8", errors="replace")
        ok &= verify_ok
    if common.sha256(original) != before:
        ok = False
        detail += " original_changed"
    log = inp / "temp" / "log.txt"
    log_text = log.read_text(encoding="utf-8", errors="replace") if log.exists() else ""
    if "CHDman selection:" not in log_text or "reason:" not in log_text:
        ok = False
        detail += " selection_log_missing"
    temp = inp / "temp"
    if temp.exists():
        leftovers = [p.name for p in temp.iterdir() if p.name.startswith(("native-", "disc-"))]
        if leftovers:
            ok = False
            detail += f" temp_leftovers={leftovers}"
    data = {"ok": ok, "detail": detail, "chd": str(chds[0]) if chds else "", "verify_ok": verify_ok,
            "extract_ok": extract_ok, "cue_text": cue_text, "input": str(inp), "output": str(out)}
    marker.write_text(json.dumps(data, ensure_ascii=False), encoding="utf-8")
    return data


_unicode_cases = [
    ("p042_unicode_accents", "accents", "Validação ção", "ps1.iso", 5),
    ("p042_unicode_cjk", "cjk", "日本語 ディスク フォルダ", "ps1.iso", 5),
    ("p042_unicode_emoji", "emoji", "Test 🚀 folder 🎮", "ps1.iso", 5),
    ("p042_unicode_spaces", "spaces", "folder with many spaces   and more", "ps1.iso", 5),
    ("p042_long_path", "long", ("long directory name with spaces " * 5).strip(), "ps1.iso", 5),
]
for tid, key, rel, fixture, ver in _unicode_cases:
    def make_conversion(key=key, rel=rel, fixture=fixture, ver=ver):
        def runner(ctx):
            data = _unicode_conversion(ctx, key, rel, fixture, "--run-test", "PS1", ver)
            if not data["ok"]:
                raise AssertionError(data["detail"])
            return data["detail"]
        return runner
    def make_size(key=key, rel=rel, fixture=fixture, ver=ver):
        def runner(ctx):
            data = _unicode_conversion(ctx, key, rel, fixture, "--run-test", "PS1", ver)
            if data["verify_ok"] is not True or common.sha256(Path(data["chd"])) == "":
                raise AssertionError("CHD missing or verify failed")
            return "chd copied/verified"
        return runner
    common.test(tid, "unicode-staging", f"Unicode/long path conversion: {key}", 200)(make_conversion())
    common.test(tid + "_chd_size", "unicode-staging", f"Unicode/long path CHD verify/share: {key}", 30)(make_size())


@common.test("p042_unicode_multitrack_cue", "unicode-staging", "Unicode multi-track BIN/CUE conversion/logging", 200)
def unicode_multitrack(ctx):
    data = _unicode_conversion(ctx, "multitrack", "Validação 日本語 🚀", "multitrack", "--run-test", "PS1", 5)
    if not data["ok"]:
        raise AssertionError(data["detail"])
    return data["detail"]


@common.test("p042_unicode_multitrack_extract_integrity", "unicode-staging", "Unicode multi-track extraction matches original BIN hash", 60)
def unicode_multitrack_extract(ctx):
    data = _unicode_conversion(ctx, "multitrack", "Validação 日本語 🚀", "multitrack", "--run-test", "PS1", 5)
    if not data.get("extract_ok"):
        raise AssertionError("multi-track extract hash mismatch")
    return "extractcd hash_match=True"


@common.test("p042_unicode_multitrack_tracks_preserved", "unicode-staging", "Unicode multi-track extraction preserves both tracks/CUE", 60)
def unicode_multitrack_tracks(ctx):
    data = _unicode_conversion(ctx, "multitrack", "Validação 日本語 🚀", "multitrack", "--run-test", "PS1", 5)
    text = data.get("cue_text", "")
    if "TRACK 01 MODE2/2352" not in text or "TRACK 02 AUDIO" not in text:
        raise AssertionError("track metadata missing in extracted cue")
    return "TRACK 01 MODE2/2352 + TRACK 02 AUDIO"


@common.test("p042_unicode_ps2_v5", "unicode-staging", "PS2 platform conversion in Unicode path verifies", 200)
def unicode_ps2(ctx):
    data = _unicode_conversion(ctx, "ps2", "Test 🚀 PS2 ção", "ps2.iso", "--run-test", "PS2", 5)
    if not data["ok"]:
        raise AssertionError(data["detail"])
    return data["detail"]


@common.test("p042_unicode_resume_first", "conversion", "Unicode conversion first run creates verified CHD", 200)
def unicode_resume_first(ctx):
    data = _unicode_conversion(ctx, "resume", "Retomada ção 日本語", "ps1.iso", "--run-test", "PS1", 5)
    if not data["ok"]:
        raise AssertionError(data["detail"])
    return data["detail"]


@common.test("p042_unicode_resume_existing", "conversion", "Unicode resume preserves existing output unchanged", 200)
def unicode_resume_existing(ctx):
    data = _unicode_conversion(ctx, "resume", "Retomada ção 日本語", "ps1.iso", "--run-test", "PS1", 5)
    if not data["ok"]:
        raise AssertionError(data["detail"])
    chd = Path(data["chd"])
    before = common.sha256(chd)
    inp, out = Path(data["input"]), Path(data["output"])
    cp = ctx.run_app(["--run-test", inp, out, "PS1"], timeout=180)
    log = (inp / "temp" / "log.txt").read_text(encoding="utf-8", errors="replace") if (inp / "temp" / "log.txt").exists() else ""
    if cp.returncode != 0:
        raise AssertionError(f"resume rc={cp.returncode}")
    if common.sha256(chd) != before or "Existing: 1" not in log:
        raise AssertionError("resume changed output or did not report existing")
    return "existing output hash unchanged"


@common.test("p042_unicode_chd_source", "conversion", "Unicode source conversion creates CHD for CHD-input test", 200)
def unicode_chd_source(ctx):
    data = _unicode_conversion(ctx, "chd_source", "CHD ção 日本語 🚀", "ps1.iso", "--run-test", "PS1", 5)
    if not data["ok"]:
        raise AssertionError(data["detail"])
    return data["detail"]


@common.test("p042_unicode_chd_input_v5", "unicode-staging", "Existing CHD input in Unicode path re-encodes/verifies", 240)
def unicode_chd_input(ctx):
    src = _unicode_conversion(ctx, "chd_source", "CHD ção 日本語 🚀", "ps1.iso", "--run-test", "PS1", 5)
    if not src["ok"]:
        raise AssertionError("source conversion failed")
    base = ctx.shared_dir("p042") / "chd_input"
    inp, out = base / "input", base / "output"
    if inp.exists():
        shutil.rmtree(inp)
    if out.exists():
        shutil.rmtree(out)
    inp.mkdir(parents=True)
    out.mkdir(parents=True)
    chd_in = inp / "Entrada ção 日本語 🚀.chd"
    shutil.copyfile(src["chd"], chd_in)
    before = common.sha256(chd_in)
    cp = ctx.run_app(["--run-test", inp, out, "PS1"], timeout=180)
    outs = sorted(out.glob("*.chd"))
    ok = cp.returncode == 0 and len(outs) == 1 and int.from_bytes(outs[0].read_bytes()[12:16], "big") == 5
    verify_ok = False
    if ok:
        verify_ok, _ = _verify_extract_ascii(ctx, outs[0], base / "ascii-check")
        ok &= verify_ok
    if not chd_in.exists() or common.sha256(chd_in) != before:
        ok = False
    if not ok:
        raise AssertionError(f"rc={cp.returncode} outs={len(outs)} source_unchanged={chd_in.exists() and common.sha256(chd_in) == before}")
    return "CHD input re-encoded and verified"


@common.test("p042_unicode_legacy_v4", "compatibility", "Legacy CHD v4 conversion through Unicode paths succeeds", 200)
def unicode_legacy_v4(ctx):
    data = _unicode_conversion(ctx, "legacy_v4", "Legado ção 日本語 🚀", "ps1.iso", "--legacy-test", "PS1", 4)
    if not data["ok"]:
        raise AssertionError(data["detail"])
    return data["detail"]


@common.test("p042_legacy_v4_verified", "compatibility", "Legacy CHD v4 output exists and verifies", 60)
def legacy_v4_verified(ctx):
    data = _unicode_conversion(ctx, "legacy_v4", "Legado ção 日本語 🚀", "ps1.iso", "--legacy-test", "PS1", 4)
    if not data.get("verify_ok") or not Path(data["chd"]).is_file():
        raise AssertionError("v4 output missing or verify failed")
    return f"size={Path(data['chd']).stat().st_size}"


@common.test("p042_wrapper_generic_x64_simulation", "compatibility", "Simulated Intel/AMD/missing-feature x64 CPUs are wrapper-compatible (no Zen 3 gate)", 30)
def wrapper_generic_simulation(ctx):
    names = ["amd_incompatible_family", "intel_generic", "unknown_vendor_generic", "missing_avx2_generic", "os_avx_state_disabled_generic"]
    for name in names:
        c = _case(ctx, name)
        if c.get("v4_compatible") is not True or "Generic x64 CHD v4 wrapper" not in c.get("v4_reason", ""):
            raise AssertionError(f"{name} v4={c.get('v4_compatible')} reason={c.get('v4_reason')}")
    return "5 simulated x64 CPU classes wrapper-compatible"


@common.test("p042_paths_staging_cleanup_no_leftovers", "unicode-staging", "No per-invocation staging workspace leftovers", 30)
def staging_cleanup(ctx):
    root = Path(os.environ.get("TEMP", str(ctx.work))) / "DiscForgeCHD" / "stage"
    leftover = [p.name for p in root.glob("s*") if p.is_dir()] if root.exists() else []
    if leftover:
        raise AssertionError(f"leftovers={leftover}")
    return "no staging workspace leftovers"


@common.test("p042_isolation_production_localappdata_untouched", "integration", "Production LocalAppData/cache untouched by P0.4.2 tests", 60)
def p042_localappdata(ctx):
    user = common.snapshot(ctx.prod_dir)
    cache = common.snapshot(Path(ctx.prod_dir).parent / "CHD Optimizer")
    if user != ctx.prod_snapshot["user"] or cache != ctx.prod_snapshot["cache"]:
        raise AssertionError("production localappdata changed")
    return f"user_files={len(user)} cache_files={len(cache)}"


@common.test("p042_isolation_production_2_7_0_untouched", "integration", "Production versions/2.7.0 untouched", 30)
def p042_prodversions(ctx):
    snap = common.snapshot(ctx.prod_versions)
    if snap != ctx.versions_snapshot:
        raise AssertionError("versions/2.7.0 changed")
    return f"files={len(snap)}"


@common.test("p042_isolation_dev_data_cache_isolated", "integration", "Test data/cache paths are isolated under work dir", 30)
def p042_isolated(ctx):
    if not ctx.cache.is_dir() or not ctx.data_root.is_dir():
        raise AssertionError("isolated dirs missing")
    if not str(ctx.cache).startswith(str(ctx.work)) or not str(ctx.data_root).startswith(str(ctx.work)):
        raise AssertionError("data/cache outside test work dir")
    return f"cache={ctx.cache.name} data={ctx.data_root.name}"
