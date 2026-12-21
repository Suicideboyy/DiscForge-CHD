"""Versioned prior 58 application/archive/conversion/UI regression tests."""
from __future__ import annotations

import hashlib
import json
import shutil
import time
import zipfile
from pathlib import Path
from suite import common


def _sha(path: Path) -> str:
    return common.sha256(path)


def _fresh(ctx, test_id: str) -> Path:
    return ctx.test_dir(test_id)


def _archive_case(ctx, test_id, fixture_name: str, official: bool, expect_ok: bool, check=None,
                  timeout=30, max_seconds=None):
    base = _fresh(ctx, test_id)
    src = common.official_fixture(ctx, fixture_name) if official else ctx.synthetic / fixture_name
    dest = base / "dest"
    before = _sha(src)
    start = time.perf_counter()
    cp = ctx.run_app(["--archive-test", src, dest], timeout=timeout)
    elapsed = time.perf_counter() - start
    ok = cp.returncode == 0 if expect_ok else cp.returncode != 0
    detail = f"exit={cp.returncode}"
    if max_seconds is not None and elapsed > max_seconds:
        ok = False
        detail += f" exceeded {max_seconds}s"
    if check:
        msg = check(dest, base)
        if msg:
            ok = False
            detail += " " + msg
    if _sha(src) != before:
        ok = False
        detail += " source_changed"
    if not ok:
        raise AssertionError(detail + " " + (cp.stdout + cp.stderr)[-500:])
    return detail


def _expect_file(dest: Path, rel: str, content: bytes | None = None):
    p = dest / rel
    if not p.is_file():
        return f"missing {rel}"
    if content is not None and p.read_bytes() != content:
        return f"content mismatch {rel}"
    return ""


def _any_file_nonempty(dest: Path):
    return "" if any(p.is_file() and p.stat().st_size > 0 for p in dest.rglob("*")) else "empty extraction"


def _no_file(dest: Path, rel: str):
    return f"partial_file_left:{rel}" if (dest / rel).exists() else ""


def _register_archive_tests():
    cases = [
        ("prior58_archive_valid_zip", "valid.zip", False, True, "integration", lambda d, b: _expect_file(d, "folder/a.txt", b"alpha") or _expect_file(d, "folder/b.bin", bytes(range(256))), 30, None),
        ("prior58_archive_valid_empty_zip", "valid-empty.zip", False, True, "integration", lambda d, b: _expect_file(d, "empty.txt", b""), 30, None),
        ("prior58_archive_valid_zip64", "zip64-valid.zip", False, True, "integration", lambda d, b: _expect_file(d, "zip64.txt", b"zip64-payload"), 30, None),
        ("prior58_archive_corrupt_crc_zip", "corrupt-crc.zip", False, False, "security", lambda d, b: _no_file(d, "crc.txt"), 30, None),
        ("prior58_archive_corrupt_crc_zip64", "corrupt-crc-zip64.zip", False, False, "security", lambda d, b: _no_file(d, "zip64-crc.txt"), 30, None),
        ("prior58_archive_data_descriptor_zip", "data-descriptor.zip", False, True, "integration", lambda d, b: _expect_file(d, "dd.txt", b"hello data descriptor"), 30, None),
        ("prior58_archive_corrupt_data_descriptor_zip", "corrupt-data-descriptor.zip", False, False, "security", lambda d, b: _no_file(d, "dd.txt"), 30, None),
        ("prior58_archive_official_zip64", "Zip.zip64.zip", True, True, "integration", lambda d, b: _any_file_nonempty(d), 45, None),
        ("prior58_archive_official_data_descriptors", "Zip.none.datadescriptors.zip", True, True, "integration", lambda d, b: _any_file_nonempty(d), 45, None),
        ("prior58_archive_traversal_zip", "traversal.zip", False, False, "security", lambda d, b: "outside_file_created" if (b / "outside.txt").exists() else "", 30, None),
        ("prior58_archive_duplicate_zip", "duplicate.zip", False, False, "security", None, 30, None),
        ("prior58_archive_zip64_negative_size", "zip64-negative-size.zip", False, False, "security", None, 10, 8),
        ("prior58_archive_symlink_zip", "symlink.zip", False, False, "security", None, 30, None),
        ("prior58_archive_encrypted_flag_zip", "encrypted-flag.zip", False, False, "security", None, 30, None),
        ("prior58_archive_truncated_zip", "truncated.zip", False, False, "security", None, 30, None),
        ("prior58_archive_official_rar", "Rar.rar", True, True, "integration", lambda d, b: _any_file_nonempty(d), 45, None),
        ("prior58_archive_official_rar_solid", "Rar.solid.rar", True, True, "integration", lambda d, b: _any_file_nonempty(d), 45, None),
        ("prior58_archive_official_rar_multi", "Rar.multi.part01.rar", True, True, "integration", lambda d, b: _any_file_nonempty(d), 60, None),
        ("prior58_archive_official_rar_encrypted", "Rar.Encrypted.rar", True, False, "security", None, 45, None),
        ("prior58_archive_official_rar_malformed", "Rar.malformed_512byte.rar", True, False, "security", None, 45, None),
        ("prior58_archive_official_7z", "7Zip.LZMA.7z", True, True, "integration", lambda d, b: _any_file_nonempty(d), 45, None),
        ("prior58_archive_official_7z_solid", "7Zip.solid.1block.7z", True, True, "integration", lambda d, b: _any_file_nonempty(d), 45, None),
        ("prior58_archive_official_7z_encrypted", "7Zip.LZMA.Aes.7z", True, False, "security", None, 45, None),
        ("prior58_archive_official_7z_multi", "7Zip.ZSTD.Split.7z.001", True, True, "integration", lambda d, b: _any_file_nonempty(d), 60, None),
        ("prior58_archive_official_tar", "Tar.tar", True, True, "integration", lambda d, b: _any_file_nonempty(d), 45, None),
        ("prior58_archive_official_tar_gz", "Tar.tar.gz", True, True, "integration", lambda d, b: _any_file_nonempty(d), 45, None),
        ("prior58_archive_official_tar_symlink", "TarWithSymlink.tar.gz", True, False, "security", None, 45, None),
    ]
    for tid, fname, official, ok, category, check, timeout, max_seconds in cases:
        def make(tid=tid, fname=fname, official=official, ok=ok, check=check, timeout=timeout, max_seconds=max_seconds):
            def runner(ctx):
                return _archive_case(ctx, tid, fname, official, ok, check, timeout, max_seconds)
            return runner
        common.test(tid, category, f"Archive regression: {fname} (expect {'extract' if ok else 'reject'})", timeout + 5)(make())


_register_archive_tests()


@common.test("prior58_tools_staged_chdman_hash", "integrity", "Staged chdman variants match pinned hashes and old chdman.exe absent", 60)
def tools_staged_chdman_hash(ctx):
    cache_dir = ctx.pinned_cache_dir()
    if not cache_dir:
        raise AssertionError("pinned staged cache directory not found")
    names = sorted(p.name for p in cache_dir.iterdir() if p.is_file())
    expected = sorted(common.PINNED_BINARIES)
    if names != expected:
        raise AssertionError(f"staged files={names} expected={expected}")
    for name, h in common.PINNED_BINARIES.items():
        if _sha(cache_dir / name) != h:
            raise AssertionError(f"hash mismatch for {name}")
    return f"staged={names}"


@common.test("prior58_tools_staged_chdv4_hash", "integrity", "Staged generic CHD v4 wrapper hash matches bundled pinned file", 60)
def tools_staged_chdv4_hash(ctx):
    tool = ctx.selected_tool("v4")
    if not tool:
        raise AssertionError("staged chd-v4.exe not found")
    if _sha(tool) != common.PINNED_BINARIES["chd-v4.exe"]:
        raise AssertionError(f"staged v4 hash mismatch: {_sha(tool)}")
    if _sha(ctx.repo / "fontes/tools/chd-v4.exe") != common.PINNED_BINARIES["chd-v4.exe"]:
        raise AssertionError("repo chd-v4.exe hash mismatch")
    return str(tool)


def _verify_chd(ctx, chd: Path, timeout=30):
    tool = ctx.selected_tool("chdman")
    if not tool:
        raise common.TestBlocked("selected chdman not staged")
    cp = subprocess.run([str(tool), "verify", "-i", str(chd)], capture_output=True,
                        text=True, encoding="utf-8", errors="replace", timeout=timeout)
    return cp.returncode == 0, f"verify_exit={cp.returncode}"


import subprocess  # noqa: E402


def _chd_version(path: Path) -> int:
    return int.from_bytes(path.read_bytes()[12:16], "big")


def _conversion_shared(ctx, name: str, fixture: str, mode: str, platform: str, expected_version: int,
                       expect_code: int = 0, delete_expected: bool = False, allow_partial: bool = False):
    base = ctx.shared_dir("prior58") / name
    marker = base / "marker.json"
    if marker.is_file():
        data = json.loads(marker.read_text(encoding="utf-8"))
        if data.get("ok"):
            return data
    if base.exists():
        shutil.rmtree(base)
    base.mkdir(parents=True)
    src_input = ctx.conv / fixture / "input"
    input_dir = base / "input"
    shutil.copytree(src_input, input_dir)
    output_dir = base / "output"
    output_dir.mkdir()
    before = {}
    for p in input_dir.rglob("*"):
        if p.is_file() and "temp" not in p.parts and p.name != "app-test.log":
            before[str(p.relative_to(input_dir))] = _sha(p)
    cp = ctx.run_app([mode, input_dir, output_dir, platform], timeout=180)
    ok = cp.returncode == expect_code
    details = [f"exit={cp.returncode}"]
    chds = sorted(output_dir.glob("*.chd"))
    verify_ok = False
    if expect_code == 0:
        if len(chds) != 1:
            ok = False
            details.append(f"chd_count={len(chds)}")
        else:
            ver = _chd_version(chds[0])
            details.append(f"version={ver} size={chds[0].stat().st_size}")
            if ver != expected_version:
                ok = False
                details.append(f"expected_version={expected_version}")
            verify_ok, vdetail = _verify_chd(ctx, chds[0])
            details.append(vdetail)
            if not verify_ok:
                ok = False
    else:
        if chds and not allow_partial:
            ok = False
            details.append(f"unexpected_chd={len(chds)}")
        if chds and allow_partial:
            details.append(f"partial_chd={len(chds)}")
    for rel, old_hash in before.items():
        p = input_dir / rel
        if rel.lower().endswith((".zip", ".rar", ".7z", ".001", ".tar", ".gz", ".tgz")) and delete_expected:
            if p.exists():
                ok = False
                details.append(f"archive_not_deleted:{rel}")
        elif not p.exists() or _sha(p) != old_hash:
            ok = False
            details.append(f"original_changed:{rel}")
    temp_dir = input_dir / "temp"
    if temp_dir.exists():
        left = [p.name for p in temp_dir.iterdir() if p.name.startswith("native-")]
        if left:
            ok = False
            details.append(f"native_left={left}")
    pending = [p.name for p in output_dir.iterdir() if p.name.startswith(".chdopt-")]
    if pending:
        ok = False
        details.append(f"pending_left={pending}")
    log_path = input_dir / "app-test.log"
    if log_path.is_file():
        tail = log_path.read_text(encoding="utf-8", errors="replace").splitlines()[-1:]
        details.append("log=" + (" | ".join(tail)[:180]))
    data = {"ok": ok, "details": " ".join(details), "chds": [str(p) for p in chds],
            "verify_ok": verify_ok, "input_dir": str(input_dir), "output_dir": str(output_dir),
            "log_path": str(log_path)}
    marker.write_text(json.dumps(data), encoding="utf-8")
    return data


def _ensure_conversion(ctx, name, fixture, mode, platform, expected_version, **kwargs):
    data = _conversion_shared(ctx, name, fixture, mode, platform, expected_version, **kwargs)
    if not data["ok"]:
        raise AssertionError(data["details"])
    return data


def _register_conversion_tests():
    specs = [
        ("prior58_chd_ps1_v5_chdman_verify", "ps1_v5", "ps1_v5", "--run-test", "PS1", 5, {}, "compatibility", True),
        ("prior58_conversion_ps1_v5", "ps1_v5", "ps1_v5", "--run-test", "PS1", 5, {}, "conversion", False),
        ("prior58_chd_ps2_v5_chdman_verify", "ps2_v5", "ps2_v5", "--run-test", "PS2", 5, {}, "compatibility", True),
        ("prior58_conversion_ps2_v5", "ps2_v5", "ps2_v5", "--run-test", "PS2", 5, {}, "conversion", False),
        ("prior58_chd_ps1_resume_existing_chdman_verify", "ps1_v5", "ps1_v5", "--run-test", "PS1", 5, {}, "compatibility", True),
        ("prior58_chd_ps1_v4_chdman_verify", "ps1_v4", "ps1_v4", "--legacy-test", "PS1", 4, {}, "compatibility", True),
        ("prior58_conversion_ps1_v4", "ps1_v4", "ps1_v4", "--legacy-test", "PS1", 4, {}, "conversion", False),
        ("prior58_chd_ps1_multitrack_chdman_verify", "ps1_multitrack", "ps1_multitrack", "--run-test", "PS1", 5, {}, "compatibility", True),
        ("prior58_conversion_ps1_multitrack", "ps1_multitrack", "ps1_multitrack", "--run-test", "PS1", 5, {}, "conversion", False),
        ("prior58_conversion_cancel", "cancel", "cancel", "--cancel-test", "PS1", 5, {"expect_code": 2}, "integration", False),
        ("prior58_conversion_stop", "stop", "stop", "--stop-test", "PS1", 5, {"expect_code": 2, "allow_partial": True}, "conversion", False),
        ("prior58_chd_auto_ps2_chdman_verify", "auto", "auto", "--auto-test", "PS1", 5, {}, "compatibility", True),
        ("prior58_conversion_auto_ps2", "auto", "auto", "--auto-test", "PS1", 5, {}, "conversion", False),
        ("prior58_chd_delete_archive_chdman_verify", "delete", "delete", "--delete-test", "PS1", 5, {"delete_expected": True}, "compatibility", True),
        ("prior58_conversion_delete_archive", "delete", "delete", "--delete-test", "PS1", 5, {"delete_expected": True}, "conversion", False),
        ("prior58_chd_tgz_nested_chdman_verify", "tgz_nested", "tgz_nested", "--run-test", "PS1", 5, {}, "compatibility", True),
        ("prior58_conversion_tgz_nested", "tgz_nested", "tgz_nested", "--run-test", "PS1", 5, {}, "conversion", False),
        ("prior58_conversion_corrupt_delete", "corrupt_delete", "corrupt_delete", "--delete-test", "PS1", 5, {"expect_code": 1}, "security", False),
    ]
    for tid, name, fixture, mode, platform, ver, kw, cat, verify_only in specs:
        def make(name=name, fixture=fixture, mode=mode, platform=platform, ver=ver, kw=kw, verify_only=verify_only):
            def runner(ctx):
                if verify_only:
                    data = _ensure_conversion(ctx, name, fixture, mode, platform, ver, **kw)
                    if not data["verify_ok"]:
                        raise AssertionError("chdman verify failed")
                    return data["details"]
                data = _ensure_conversion(ctx, name, fixture, mode, platform, ver, **kw)
                return data["details"]
            return runner
        common.test(tid, cat, f"Prior conversion scenario {name}", 200)(make())


_register_conversion_tests()


@common.test("prior58_conversion_ps1_resume_existing", "conversion", "Existing CHD output is preserved unchanged on resumed conversion", 200)
def resume_existing(ctx):
    base = _fresh(ctx, "prior58_conversion_ps1_resume_existing")
    input_dir = base / "input"
    shutil.copytree(ctx.conv / "ps1_v5/input", input_dir)
    out = base / "output"
    out.mkdir()
    cp1 = ctx.run_app(["--run-test", input_dir, out, "PS1"], timeout=180)
    chds = sorted(out.glob("*.chd"))
    if cp1.returncode != 0 or len(chds) != 1:
        raise AssertionError(f"first conversion failed rc={cp1.returncode}")
    before = _sha(chds[0])
    cp2 = ctx.run_app(["--run-test", input_dir, out, "PS1"], timeout=180)
    after_chds = sorted(out.glob("*.chd"))
    log = (input_dir / "app-test.log").read_text(encoding="utf-8", errors="replace") if (input_dir / "app-test.log").exists() else ""
    if cp2.returncode != 0 or len(after_chds) != 1 or _sha(after_chds[0]) != before or "Existing: 1" not in log:
        raise AssertionError(f"resume failed rc={cp2.returncode} unchanged={_sha(after_chds[0]) == before}")
    return "existing output unchanged"


@common.test("prior58_conversion_ps1_resume_hash", "conversion", "Resume second run keeps identical CHD hash", 200)
def resume_hash(ctx):
    base = _fresh(ctx, "prior58_conversion_ps1_resume_hash")
    input_dir = base / "input"
    shutil.copytree(ctx.conv / "ps1_v5/input", input_dir)
    out = base / "output"
    out.mkdir()
    cp1 = ctx.run_app(["--run-test", input_dir, out, "PS1"], timeout=180)
    chds = sorted(out.glob("*.chd"))
    if cp1.returncode != 0 or len(chds) != 1:
        raise AssertionError(f"first conversion failed rc={cp1.returncode}")
    before = _sha(chds[0])
    cp2 = ctx.run_app(["--run-test", input_dir, out, "PS1"], timeout=180)
    after = sorted(out.glob("*.chd"))
    if cp2.returncode != 0 or len(after) != 1 or _sha(after[0]) != before:
        raise AssertionError(f"hash changed on resume rc={cp2.returncode}")
    return before


@common.test("prior58_conversion_stop_partial", "conversion", "Stop-after-current leaves at most one partial output", 200)
def stop_partial(ctx):
    data = _ensure_conversion(ctx, "stop", "stop", "--stop-test", "PS1", 5, expect_code=2, allow_partial=True)
    chds = sorted(Path(data["output_dir"]).glob("*.chd"))
    if not (0 <= len(chds) <= 1):
        raise AssertionError(f"outputs={len(chds)}")
    return f"outputs={len(chds)}"


@common.test("prior58_conversion_crc_error_bilingual", "security", "Corrupt delete-test archive reports CRC32 mismatch in EN/PT", 200)
def crc_bilingual(ctx):
    data = _ensure_conversion(ctx, "corrupt_delete", "corrupt_delete", "--delete-test", "PS1", 5, expect_code=1)
    log = Path(data["log_path"]).read_text(encoding="utf-8", errors="replace") if Path(data["log_path"]).exists() else ""
    if "CRC32 mismatch" not in log or "CRC32 inválido" not in log:
        raise AssertionError("bilingual CRC32 error missing from log")
    return "log contains English and Portuguese CRC32 error"


@common.test("prior58_function_report_test", "integration", "Diagnostic report ZIP generated <=10MB", 60)
def report_test(ctx):
    base = _fresh(ctx, "prior58_function_report_test")
    report_in = base / "input"
    report_in.mkdir()
    report_zip = base / "diagnostic.zip"
    cp = ctx.run_app(["--report-test", report_in, report_zip], timeout=30)
    entries = zipfile.ZipFile(report_zip).namelist() if report_zip.is_file() else []
    if cp.returncode != 0 or not report_zip.is_file() or report_zip.stat().st_size > 10_000_000:
        raise AssertionError(f"exit={cp.returncode} zip={report_zip.is_file()} entries={entries}")
    return f"entries={entries}"


@common.test("prior58_function_cover_test_ps2", "integration", "PS2 cover fallback fetch works or reports blocked", 60)
def cover_test(ctx):
    base = _fresh(ctx, "prior58_function_cover_test_ps2")
    cover_out = base / "cover.jpg"
    try:
        cp = ctx.run_app(["--cover-test", "SLUS-21296", cover_out], timeout=45)
    except subprocess.TimeoutExpired:
        raise common.TestBlocked("cover network timeout")
    if cp.returncode != 0 or not cover_out.is_file() or cover_out.stat().st_size <= 100:
        raise common.TestBlocked(f"live network/fixture unavailable rc={cp.returncode}")
    data = cover_out.read_bytes()[:8]
    if not (data.startswith(b"\xff\xd8") or data.startswith(b"\x89PNG")):
        raise AssertionError("cover payload invalid magic")
    return f"bytes={cover_out.stat().st_size}"


_ui_cache = {}


def _ensure_ui_smoke(ctx):
    shared = ctx.shared_dir("ui-smoke")
    marker = shared / "marker.json"
    if marker.is_file():
        data = json.loads(marker.read_text(encoding="utf-8"))
        return data
    from suite.isolated_desktop import run_on_isolated_desktop
    ui_dir = shared / "run"
    ui_dir.mkdir(parents=True, exist_ok=True)
    ui_report = ui_dir / "report.txt"
    try:
        cp_rc = run_on_isolated_desktop(ctx.app, ["--ui-smoke", str(ui_report)],
                                        cwd=ctx.app_root, env=ctx.env(), timeout=180)
        launch_error = ""
    except Exception as exc:
        cp_rc = 1
        launch_error = str(exc)
    shots = sorted(ui_dir.glob("*.png"))
    text = ui_report.read_text(encoding="utf-8", errors="replace") if ui_report.is_file() else ""
    ok = cp_rc == 0 and ui_report.is_file() and not text.startswith("FAILURE:") and all(x in text for x in
        ["WinUI3=OK", "Accessibility=OK", "Reflow after language=OK", "Startup language=OK"]) and len(shots) >= 6
    data = {"ok": ok, "rc": cp_rc, "report": str(ui_report), "text": text,
            "shots": len(shots), "detail_tail": (text + " " + launch_error)[-400:]}
    marker.write_text(json.dumps(data), encoding="utf-8")
    return data


@common.test("prior58_ui_ui_smoke", "ui-smoke", "WinUI/WebView2/accessibility/reflow UI smoke and snapshots", 220)
def ui_smoke(ctx):
    data = _ensure_ui_smoke(ctx)
    if not data["ok"]:
        raise AssertionError(f"ui_smoke failed rc={data['rc']} shots={data['shots']} {data['detail_tail']}")
    return f"exit=0 shots={data['shots']}"


@common.test("prior58_ui_preferences_persisted", "ui-smoke", "UI smoke persisted DEV-isolated preferences JSON", 30)
def ui_prefs(ctx):
    data = _ensure_ui_smoke(ctx)
    prefs = ctx.data_root / "DiscForge CHD/preferences.json"
    if not data["ok"] or not prefs.is_file() or prefs.stat().st_size == 0:
        raise AssertionError(f"preferences missing: {prefs}")
    return str(prefs)


@common.test("prior58_ui_dev_logs_isolated", "ui-smoke", "UI smoke wrote isolated DEV logs", 30)
def ui_logs(ctx):
    data = _ensure_ui_smoke(ctx)
    logs = list((ctx.data_root / "DiscForge CHD/logs").glob("session-*.log"))
    if not data["ok"] or not logs:
        raise AssertionError("no isolated session logs")
    return f"logs={len(logs)}"


@common.test("prior58_ui_webview2_telemetry_status", "ui-smoke", "UI smoke reports native telemetry/Mica status OK (WebView2 retired)", 30)
def ui_webview(ctx):
    data = _ensure_ui_smoke(ctx)
    text = data["text"]
    wv_line = next((l for l in text.splitlines() if l.startswith("WebView2=")), "")
    ok = data["ok"] and "WebView2=Not used (native charts)" in text and "Telemetry=OK" in text and "Unavailable" not in wv_line
    if not ok:
        raise AssertionError("Native telemetry/WebView2 status missing or unexpected")
    return " | ".join(l for l in text.splitlines() if l.startswith(("WebView2=", "Telemetry=", "Mica=", "HighContrast=")))


@common.test("prior58_isolation_production_localappdata_untouched", "integration", "Production LocalAppData and cache untouched by isolated tests", 60)
def prod_untouched(ctx):
    user = common.snapshot(ctx.prod_dir)
    cache = common.snapshot(Path(ctx.prod_dir).parent / "CHD Optimizer")
    # Use recorded default local caches from context snapshot.
    if user != ctx.prod_snapshot["user"] or cache != ctx.prod_snapshot["cache"]:
        raise AssertionError("production LocalAppData changed")
    return f"user_files={len(user)} cache_files={len(cache)}"
