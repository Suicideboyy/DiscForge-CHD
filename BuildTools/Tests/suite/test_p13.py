"""P1.3/P1.4 tests: Stop Now responsiveness/cleanup/restart, normal window close,
early metadata during extraction, automatic queue restore, settings/changelog,
compatibility notes/matrix and residual data cleanup."""
from __future__ import annotations

import json
import os
import shutil
import time
import zipfile
from pathlib import Path

from suite import common
from suite.isolated_desktop import run_on_isolated_desktop

REPO = Path(__file__).resolve().parents[3]


def _self(ctx, case: str, timeout: int = 180) -> dict:
    work = ctx.test_dir("p13_" + case)
    out = work / f"{case}.json"
    cp = ctx.run_app(["--p13-test", case, str(out)], timeout=timeout)
    if not out.is_file():
        raise AssertionError(f"{case}: no report rc={cp.returncode} {(cp.stdout + cp.stderr)[-400:]}")
    data = json.loads(out.read_text(encoding="utf-8"))
    if cp.returncode != 0 or data.get("passed") is not True:
        raise AssertionError(f"{case}: rc={cp.returncode} {data.get('detail')}")
    return data


def _iso_bytes(system: str, serial: str, size: int = 16 * 1024 * 1024) -> bytes:
    base = common.build_iso_bytes(system, serial)
    if size <= len(base):
        return base[:size]
    return base + b"\x00" * (size - len(base))


def _slow_archive(path: Path, system: str, serial: str) -> None:
    data = _iso_bytes(system, serial)
    with zipfile.ZipFile(path, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=6) as z:
        z.writestr(f"{serial}.iso", data)


def _desktop(ctx, args: list[str], data_root: Path, extra_env: dict | None = None,
             timeout: int = 120) -> int:
    env = ctx.env({"CHDOPT_DATA_ROOT": str(data_root),
                   "CHDOPT_TEST_CACHE": str(data_root.parent / "cache")})
    if extra_env:
        env.update(extra_env)
    return run_on_isolated_desktop(ctx.app, args, cwd=ctx.app_root, env=env, timeout=timeout)


def _startup(ctx, tag: str, prefs: dict, fixture_builder=None, alternate: str = "",
             timeout: int = 150, work: Path | None = None) -> tuple[dict, Path]:
    work = work or ctx.test_dir("p13_startup_" + tag)
    data_root = work / "data"
    data_root.mkdir(parents=True, exist_ok=True)
    pref_dir = data_root / "DiscForge CHD"
    pref_dir.mkdir(parents=True, exist_ok=True)
    pref_path = pref_dir / "preferences.json"
    pref_path.write_text(json.dumps(prefs), encoding="utf-8")
    report = work / "report.json"
    args = ["--p13-startup-test", str(report)]
    if alternate:
        args.append(alternate)
    rc = _desktop(ctx, args, data_root, timeout=timeout)
    if rc != 0 or not report.is_file():
        raise AssertionError(f"startup {tag}: rc={rc} report={report.is_file()} "
                             f"{(report.read_text(encoding='utf-8') if report.is_file() else '')[:500]}")
    return json.loads(report.read_text(encoding="utf-8")), pref_path


@common.test("p13_queue_analysis_cancel_helpers", "integration",
             "Cancelling queue analysis stops active chdman info helper scan promptly", 120)
def queue_cancel(ctx):
    data = _self(ctx, "queue_cancel", timeout=120)
    m = data.get("metrics", {})
    if m.get("cancelStopMs", 99999) > 4000:
        raise AssertionError(f"queue analysis cancel too slow: {m}")
    return data["detail"]


@common.test("p13_early_metadata_during_extraction", "integration",
             "Early serial/platform metadata emitted as GUI_GAME during extraction (timestamps), single extraction",
             120)
def early_metadata(ctx):
    data = _self(ctx, "early_metadata", timeout=120)
    m = data.get("metrics", {})
    if not (m.get("extractionStartMs", 999999) <= m.get("earlyMetadataMs", -1) < m.get("conversionStartMs", -1)):
        raise AssertionError(f"timestamp order invalid: {m}")
    return data["detail"]


@common.test("p13_cancel_extraction_responsive_clean", "security",
             "Stop Now during extraction: non-blocking cancel, cleanup, no output/leftovers, source preserved",
             120)
def cancel_extraction(ctx):
    data = _self(ctx, "cancel_extraction", timeout=120)
    m = data.get("metrics", {})
    if m.get("cancelCallMs", 999) >= 250 or m.get("completionAfterCancelMs", 99999) >= 8000:
        raise AssertionError(f"cancel latency too high: {m}")
    return data["detail"]


@common.test("p13_cancel_prefetch_responsive_clean", "security",
             "Stop Now during prefetch: cancellation logs, no native-* dirs, both archives preserved",
             120)
def cancel_prefetch(ctx):
    data = _self(ctx, "cancel_prefetch", timeout=120)
    return data["detail"]


@common.test("p13_cancel_encoding_responsive_clean", "security",
             "Stop Now during encoding: helper process terminated, no partial/pending output, source preserved",
             120)
def cancel_encoding(ctx):
    data = _self(ctx, "cancel_encoding", timeout=120)
    return data["detail"]


@common.test("p13_cancel_verification_clean", "security",
             "Stop Now during verification: no publication, pending removed, source preserved",
             120)
def cancel_verify(ctx):
    data = _self(ctx, "cancel_verify", timeout=120)
    return data["detail"]


@common.test("p13_cancel_post_verify_preserves_chd", "security",
             "Late cancellation after verification keeps verified CHD and cleans temporaries",
             120)
def cancel_post_verify(ctx):
    data = _self(ctx, "cancel_post_verify", timeout=120)
    return data["detail"]


@common.test("p13_preferences_restore_no_erase", "unit",
             "Explicit files/missing paths persist in schema 2 without erasing saved preferences",
             120)
def prefs_restore(ctx):
    return _self(ctx, "preferences_restore")["detail"]


@common.test("p13_changelog_single_dev_entry", "unit",
             "Changelog has one 2.8.0 release entry with exactly 10 PT/EN topics and stable 2.7.0 history",
             120)
def changelog(ctx):
    return _self(ctx, "changelog")["detail"]


@common.test("p13_settings_translations", "unit",
             "Settings sections, cancellation/close states and queue restore messages localized EN/PT",
             120)
def settings_translations(ctx):
    return _self(ctx, "settings_translations")["detail"]


@common.test("p13_profile_compatibility_notes", "unit",
             "Six profiles retain exact parameters with zstd/modern/legacy compatibility caveats",
             120)
def profile_notes(ctx):
    return _self(ctx, "profile_notes")["detail"]


@common.test("p13_compatibility_matrix_docs", "unit",
             "P1.3 compatibility matrix documents profiles, codecs, emulators and evidence categories EN/PT",
             60)
def compat_matrix(ctx):
    for rel in ("docs/COMPATIBILITY.md", "docs/pt-BR/COMPATIBILITY.md"):
        p = ctx.repo / rel
        if not p.is_file():
            raise AssertionError(f"missing {rel}")
        text = p.read_text(encoding="utf-8")
        for token in ("PS1: Performance", "PS1: Smallest size", "PS2: Performance",
                      "PS2: Smallest size", "Legacy: CHD v4", "Manual"):
            if token not in text:
                raise AssertionError(f"{rel} missing profile {token}")
        low = text.lower()
        portuguese = "pt-BR" in rel
        markers = (("testado localmente", "documentado", "desconhecido") if portuguese
                   else ("tested locally", "documented", "unknown"))
        for marker in markers + ("duckstation", "pcsx2", "retroarch", "libchdr", "verify"):
            if marker not in low:
                raise AssertionError(f"{rel} missing compatibility evidence marker {marker}")
        negative = (("não execut", "não foi execut", "não foi realiz") if portuguese
                    else ("not executed",))
        if not any(marker in low for marker in negative):
            raise AssertionError(f"{rel} does not distinguish emulator runtime evidence from chdman verify")
    return "compatibility matrix EN/PT covers 6 profiles, codecs, emulators and tested/documented/unknown labels"


def _cancel_ui_fixture(ctx, tag: str):
    work = ctx.test_dir("p13_ui_" + tag)
    inp = work / "input"
    out = work / "output"
    inp.mkdir(parents=True, exist_ok=True)
    out.mkdir(parents=True, exist_ok=True)
    _slow_archive(inp / "SLUS-20001.zip", "PS2", "SLUS-20001")
    return work, inp, out


@common.test("p13_ui_cancel_responsive_restart", "ui-smoke",
             "Isolated UI Stop Now: immediate log, responsive UI, clean completion and conversion can restart",
             180)
def ui_cancel(ctx):
    work, inp, out = _cancel_ui_fixture(ctx, "cancel")
    report = work / "cancel.json"
    rc = _desktop(ctx, ["--p13-ui-cancel-test", str(report), "cancel", str(inp), str(out), ""],
                  work / "data", {"CHDOPT_TEST_EXTRACT_DELAY_MS": "20"}, timeout=120)
    if not report.is_file():
        raise AssertionError(f"cancel UI report missing rc={rc}")
    data = json.loads(report.read_text(encoding="utf-8"))
    if not data.get("passed") or not data.get("restartOk") or data.get("outputChds") != 0:
        raise AssertionError(f"cancel UI failed: {data}")
    if data.get("cancelCallMs", 9999) > 500 or data.get("cancelCompletedMs", 99999) > 10000:
        raise AssertionError(f"cancel UI latency too high: {data}")
    if not data.get("immediateLog") or not data.get("cleanupLogged") or data.get("uiPingMs", 9999) > 1000:
        raise AssertionError(f"cancel UI feedback/responsiveness failed: {data}")
    if not data.get("sourceUnchanged") or data.get("leftovers") or data.get("pendingTemps"):
        raise AssertionError(f"cancel UI cleanup/integrity failed: {data}")
    return (f"cancel call {data['cancelCallMs']}ms, UI ping {data['uiPingMs']}ms, "
            f"completion {data['cancelCompletedMs']}ms, restartChds={data.get('restartChds')}")


@common.test("p13_ui_close_normal_while_running", "ui-smoke",
             "Isolated UI normal window close while converting cancels, cleans, preserves source and exits",
             180)
def ui_close(ctx):
    work, inp, out = _cancel_ui_fixture(ctx, "close")
    report = work / "close.json"
    rc = _desktop(ctx, ["--p13-ui-cancel-test", str(report), "close", str(inp), str(out), ""],
                  work / "data", {"CHDOPT_TEST_EXTRACT_DELAY_MS": "20"}, timeout=120)
    if not report.is_file():
        raise AssertionError(f"close UI report missing rc={rc}")
    data = json.loads(report.read_text(encoding="utf-8"))
    if not data.get("passed") or data.get("running") is not False or data.get("closed") is not True:
        raise AssertionError(f"close UI failed: {data}")
    if data.get("closeMs", 99999) > 10000 or not data.get("sourceUnchanged"):
        raise AssertionError(f"close UI latency/integrity failed: {data}")
    if data.get("leftovers") or data.get("pendingTemps") or data.get("outputChds") != 0:
        raise AssertionError(f"close UI cleanup failed: {data}")
    return f"close completed in {data['closeMs']}ms, source preserved, no leftovers/pending/output"


@common.test("p13_startup_restore_empty_missing_explicit", "ui-smoke",
             "Startup restores valid empty folder, reports missing paths, respects explicit files without erasing prefs",
             180)
def startup_basic(ctx):
    work = ctx.test_dir("p13_startup_basic")
    empty = work / "empty"
    empty.mkdir()
    out = work / "out"
    report, pref_path = _startup(ctx, "empty", {
        "SchemaVersion": 2, "Input": str(empty), "Output": str(out),
        "Profile": "ps1-performance", "Language": "en", "Online": False, "DeleteOriginal": False
    })
    if not report.get("passed") or report.get("running") or report.get("queueCount") != 0:
        raise AssertionError(f"empty restore report invalid: {report}")
    if not report.get("startupAutoRestoreStarted") or not report.get("pathNoticeOpen"):
        raise AssertionError(f"empty restore state/notice invalid: {report}")
    if report.get("preferencesInput") != str(empty) or report.get("preferencesOutput") != str(out):
        raise AssertionError(f"preferences erased: {report}")

    missing_in = work / "missing-input"
    missing_out = work / "missing-output"
    missing_report, missing_pref = _startup(ctx, "missing", {
        "SchemaVersion": 2, "Input": str(missing_in), "Output": str(missing_out),
        "Profile": "ps1-performance", "Language": "en", "Online": False, "DeleteOriginal": False
    })
    if not missing_report.get("passed") or missing_report.get("running"):
        raise AssertionError(f"missing path report invalid: {missing_report}")
    if missing_report.get("startupAutoRestoreStarted") or missing_report.get("queueCount") != 0:
        raise AssertionError(f"missing path triggered queue: {missing_report}")
    if not missing_report.get("pathNoticeOpen"):
        raise AssertionError("missing paths notice not shown")
    saved_missing = json.loads(missing_pref.read_text(encoding="utf-8"))
    if saved_missing.get("Input") != str(missing_in) or saved_missing.get("Output") != str(missing_out):
        raise AssertionError("missing path preferences erased")

    folder = work / "explicit"
    folder.mkdir()
    a = folder / "SLUS-00001.iso"
    b = folder / "SLUS-00002.iso"
    extra = folder / "EXTRA-00003.iso"
    common.write_iso(a, "PS1", "SLUS-00001")
    common.write_iso(b, "PS1", "SLUS-00002")
    common.write_iso(extra, "PS1", "EXTRA-00003")
    missing_file = folder / "gone.iso"
    explicit_report, explicit_pref = _startup(ctx, "explicit", {
        "SchemaVersion": 2, "Input": str(folder), "Output": str(out),
        "Profile": "ps1-performance", "Language": "en", "Online": False, "DeleteOriginal": False,
        "ExplicitFiles": [str(a), str(b), str(missing_file)]
    })
    names = explicit_report.get("queueNames", [])
    if not explicit_report.get("passed") or explicit_report.get("queueCount") != 2:
        raise AssertionError(f"explicit restore count invalid: {explicit_report}")
    if sorted(names) != ["SLUS-00001.iso", "SLUS-00002.iso"]:
        raise AssertionError(f"explicit restore ignored selection: {names}")
    saved_explicit = json.loads(explicit_pref.read_text(encoding="utf-8"))
    if saved_explicit.get("ExplicitFiles") != [str(a), str(b), str(missing_file)]:
        raise AssertionError(f"explicit files were erased/changed: {saved_explicit.get('ExplicitFiles')}")
    if explicit_report.get("running"):
        raise AssertionError("startup restored queue auto-started conversion")

    # Explicit selection takes precedence: when every explicit file is missing,
    # the saved folder must not be scanned instead and preferences stay preserved.
    all_missing_report, all_missing_pref = _startup(ctx, "explicit_missing", {
        "SchemaVersion": 2, "Input": str(folder), "Output": str(out),
        "Profile": "ps1-performance", "Language": "en", "Online": False, "DeleteOriginal": False,
        "ExplicitFiles": [str(missing_file)]
    })
    if not all_missing_report.get("passed") or all_missing_report.get("queueCount") != 0:
        raise AssertionError(f"all-missing explicit fell back to folder scan: {all_missing_report}")
    if all_missing_report.get("startupAutoRestoreStarted") or all_missing_report.get("running"):
        raise AssertionError(f"all-missing explicit started analysis/conversion: {all_missing_report}")
    if not all_missing_report.get("pathNoticeOpen"):
        raise AssertionError("all-missing explicit path notice missing")
    saved_all_missing = json.loads(all_missing_pref.read_text(encoding="utf-8"))
    if saved_all_missing.get("ExplicitFiles") != [str(missing_file)]:
        raise AssertionError("all-missing explicit files were erased")
    return "empty/missing/explicit restores verified; preferences and missing paths preserved; no auto-start"


def _write_many(folder: Path, n: int, prefix: str = "Game") -> None:
    folder.mkdir(parents=True, exist_ok=True)
    payload = b"\x00" * 2048
    for i in range(n):
        (folder / f"{prefix} {i:04d}.iso").write_bytes(payload)


@common.test("p13_startup_restore_642_5000_entries", "ui-smoke",
             "Startup auto-restores 642 and 5000 entry queues in background without auto-starting conversion",
             300)
def startup_large(ctx):
    work = ctx.test_dir("p13_startup_large")
    out = work / "out"
    details = []
    for n in (642, 5000):
        folder = work / f"queue{n}"
        _write_many(folder, n)
        started = time.perf_counter()
        report, _ = _startup(ctx, f"queue{n}", {
            "SchemaVersion": 2, "Input": str(folder), "Output": str(out),
            "Profile": "ps1-performance", "Language": "en", "Online": False, "DeleteOriginal": False
        }, timeout=240)
        elapsed = time.perf_counter() - started
        if not report.get("passed") or report.get("queueCount") != n:
            raise AssertionError(f"restore {n} failed: {report}")
        if not report.get("startupAutoRestoreStarted") or report.get("running"):
            raise AssertionError(f"restore {n} state invalid: {report}")
        details.append(f"{n} entries/{elapsed:.1f}s")
    return "background startup restore OK: " + ", ".join(details) + "; no auto-start"


@common.test("p13_startup_stale_analysis_discard", "ui-smoke",
             "Changing input during startup analysis discards stale queue and shows only the new folder",
             180)
def startup_change(ctx):
    work = ctx.test_dir("p13_startup_change")
    first = work / "first"
    _write_many(first, 642)
    alternate = work / "alternate"
    alternate.mkdir()
    common.write_iso(alternate / "SLUS-00001.iso", "PS1", "SLUS-00001")
    report, _ = _startup(ctx, "change", {
        "SchemaVersion": 2, "Input": str(first), "Output": str(work / "out"),
        "Profile": "ps1-performance", "Language": "en", "Online": False, "DeleteOriginal": False
    }, alternate=str(alternate), timeout=120, work=work)
    if not report.get("passed") or report.get("queueCount") != 1:
        raise AssertionError(f"stale restore not discarded: {report}")
    if report.get("queueNames") != ["SLUS-00001.iso"]:
        raise AssertionError(f"wrong queue after input change: {report.get('queueNames')}")
    if report.get("running"):
        raise AssertionError("conversion auto-started after input change")
    return "startup analysis superseded by input change; only alternate folder queue retained"


@common.test("p13_residual_data_cleanup_evidence", "integration",
             "Old local catalogs/WebView2 cache removed from DEV data; preferences preserved; evidence recorded",
             60)
def residual_cleanup(ctx):
    data = ctx.repo / "versions/DEV/data"
    ev = ctx.repo / "versions/DEV/p13-p14/residual-cleanup.json"
    if not data.is_dir() or not ev.is_file():
        raise common.TestBlocked("local DEV data/residual cleanup evidence not present (ignored under versions/DEV)")
    obsolete = [data / "CHD Optimizer/metadata/libretro-ps1.dat",
                data / "CHD Optimizer/metadata/libretro-ps2.dat"]
    if any(p.exists() for p in obsolete):
        raise AssertionError("obsolete libretro catalog still present in DEV data")
    if (data / "CHD Optimizer/WebView2").exists():
        raise AssertionError("obsolete WebView2 cache still present in DEV data")
    if not (data / "DiscForge CHD/preferences.json").is_file():
        raise AssertionError("DEV preferences missing")
    report = json.loads(ev.read_text(encoding="utf-8"))
    if report.get("freedBytes", 0) <= 0 or not report.get("removed"):
        raise AssertionError(f"residual cleanup evidence invalid: {report}")
    return f"removed obsolete DEV artifacts, freed {report['freedBytes']} bytes; prefs preserved"


@common.test("p13_p13_p14_evidence_and_adversarial_review", "integration",
             "P1.3/P1.4 evidence directory, compatibility matrix and final adversarial convergence documented",
             60)
def p13_evidence(ctx):
    spec = ctx.repo / "specs/007-p13-p14-compatibility-usability"
    for name in ("spec.md", "plan.md", "research.md", "data-model.md", "tasks.md",
                 "analysis.md", "convergence.md", "benchmark-analysis.md",
                 "review-round1.md", "review-round2.md", "review-round3.md",
                 "review-round4.md", "review-round5.md", "checklists/requirements.md",
                 "context.txt"):
        if not (spec / name).is_file():
            raise AssertionError(f"missing spec artifact {name}")
    ctx_text = (spec / "context.txt").read_text(encoding="utf-8").strip()
    if not (0 < len(ctx_text) <= 500):
        raise AssertionError(f"context length invalid: {len(ctx_text)}")
    evidence = ctx.repo / "versions/DEV/p13-p14"
    if not evidence.is_dir():
        raise common.TestBlocked("local P1.3/P1.4 evidence directory not present (ignored under versions/DEV)")
    required = ["compatibility-matrix.json", "changelog-check.json",
                "cancel-metrics.json", "early-metadata-evidence.json"]
    for name in required:
        if not (evidence / name).is_file():
            raise AssertionError(f"missing evidence {name}")
    return "P1.3/P1.4 evidence, compatibility matrix and Spec Kit/adversarial artifacts present"
