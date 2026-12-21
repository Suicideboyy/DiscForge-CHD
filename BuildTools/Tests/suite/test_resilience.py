"""P0.5 resilience/security tests: atomic prefs, private staging, jobs, faults, concurrency."""
from __future__ import annotations

import ctypes
import json
import os
import shutil
import subprocess
import time
from pathlib import Path
from suite import common


def _resilience_case(ctx, name: str):
    work = ctx.test_dir("res_" + name)
    out = work / "result.json"
    cp = ctx.run_app(["--resilience-test", name, out], timeout=60)
    if not out.is_file():
        raise AssertionError(f"{name}: no result (rc={cp.returncode})")
    data = json.loads(out.read_text(encoding="utf-8"))
    if cp.returncode != 0 or data.get("passed") is not True:
        raise AssertionError(f"{name}: {data.get('detail')}")
    return data.get("detail", name)


@common.test("p05_security_preferences_write_failure", "security", "Preferences write failure preserves old valid file and temp cleanup", 60)
def prefs_write_failure(ctx):
    return _resilience_case(ctx, "preferences_write_failure")


@common.test("p05_security_preferences_disk_full", "security", "Simulated disk-full preference write preserves old file", 60)
def prefs_disk_full(ctx):
    return _resilience_case(ctx, "preferences_disk_full")


@common.test("p05_security_http_redirect_http_blocked", "security", "HTTPS to HTTP redirect is blocked before request", 60)
def http_http(ctx):
    return _resilience_case(ctx, "http_redirect_http_blocked")


@common.test("p05_security_http_redirect_file_blocked", "security", "file/ftp/credential redirects are blocked", 60)
def http_file(ctx):
    return _resilience_case(ctx, "http_redirect_file_blocked")


@common.test("p05_security_http_initial_non_https_blocked", "security", "Initial non-HTTPS downloads are blocked", 60)
def http_initial(ctx):
    return _resilience_case(ctx, "http_initial_non_https_blocked")


def _pid_alive(pid: int) -> bool:
    kernel32 = ctypes.windll.kernel32
    kernel32.OpenProcess.argtypes = [ctypes.c_uint32, ctypes.c_int, ctypes.c_uint32]
    kernel32.OpenProcess.restype = ctypes.c_void_p
    kernel32.GetExitCodeProcess.argtypes = [ctypes.c_void_p, ctypes.POINTER(ctypes.c_uint32)]
    kernel32.CloseHandle.argtypes = [ctypes.c_void_p]
    handle = kernel32.OpenProcess(0x1000, 0, pid)
    if not handle:
        return False
    try:
        code = ctypes.c_uint32()
        if not kernel32.GetExitCodeProcess(handle, ctypes.byref(code)):
            return False
        return code.value == 259  # STILL_ACTIVE
    finally:
        kernel32.CloseHandle(handle)


def _wait_file(path: Path, proc: subprocess.Popen, timeout=20.0) -> None:
    deadline = time.time() + timeout
    while time.time() < deadline:
        if path.is_file() and path.stat().st_size > 0:
            return
        if proc.poll() is not None:
            raise AssertionError(f"holder exited early rc={proc.returncode}")
        time.sleep(0.05)
    raise AssertionError(f"timeout waiting for {path}")


def _kill_process(proc: subprocess.Popen):
    try:
        proc.kill()
    except Exception:
        pass
    try:
        proc.wait(timeout=10)
    except Exception:
        pass


def _sddl(path: Path) -> str:
    """Read the DACL SDDL directly through Win32 (no PowerShell module dependency)."""
    from ctypes import wintypes
    advapi32 = ctypes.windll.advapi32
    kernel32 = ctypes.windll.kernel32
    advapi32.GetNamedSecurityInfoW.argtypes = [
        wintypes.LPCWSTR, wintypes.DWORD, wintypes.DWORD,
        ctypes.c_void_p, ctypes.c_void_p, ctypes.c_void_p, ctypes.c_void_p,
        ctypes.POINTER(ctypes.c_void_p)]
    advapi32.GetNamedSecurityInfoW.restype = wintypes.DWORD
    advapi32.ConvertSecurityDescriptorToStringSecurityDescriptorW.argtypes = [
        ctypes.c_void_p, wintypes.DWORD, wintypes.DWORD,
        ctypes.POINTER(wintypes.LPWSTR), ctypes.POINTER(wintypes.DWORD)]
    advapi32.ConvertSecurityDescriptorToStringSecurityDescriptorW.restype = wintypes.BOOL
    kernel32.LocalFree.argtypes = [ctypes.c_void_p]
    kernel32.LocalFree.restype = ctypes.c_void_p
    descriptor = ctypes.c_void_p()
    error = advapi32.GetNamedSecurityInfoW(str(path), 1, 0x00000004, None, None, None, None,
                                           ctypes.byref(descriptor))
    if error != 0:
        raise OSError(f"GetNamedSecurityInfoW failed: {error}")
    try:
        text = wintypes.LPWSTR()
        length = wintypes.DWORD()
        if not advapi32.ConvertSecurityDescriptorToStringSecurityDescriptorW(
                descriptor, 1, 0x00000004, ctypes.byref(text), ctypes.byref(length)):
            raise OSError(f"ConvertSecurityDescriptorToStringSecurityDescriptorW failed: "
                          f"{ctypes.GetLastError()}")
        try:
            return text.value or ""
        finally:
            kernel32.LocalFree(text)
    finally:
        kernel32.LocalFree(descriptor)


@common.test("p05_security_staging_private_acl_fallback_and_orphan_recovery", "security", "Fallback ASCII staging workspace has private ACL and stale orphans recover", 120)
def staging_acl_and_recovery(ctx):
    work = ctx.test_dir("p05_staging_acl")
    unicode_tmp = work / "Tümp ção 日本語"
    unicode_tmp.mkdir(parents=True)
    env_extra = {"TEMP": str(unicode_tmp), "TMP": str(unicode_tmp)}
    actual_app = ctx.app_root / "app/DiscForge-CHD.exe"
    out1 = work / "holder1.json"
    p1 = subprocess.Popen([str(actual_app), "--staging-holder-test", str(out1), "30"],
                          cwd=str(ctx.app_root), env=ctx.env(env_extra),
                          stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
    old_ws = ""
    root = ""
    try:
        _wait_file(out1, p1)
        data = json.loads(out1.read_text(encoding="utf-8"))
        root_kind = data.get("root_kind", "")
        old_ws = data.get("workspace", "")
        root = data.get("root", "")
        if root_kind not in ("programdata", "public-documents", "public"):
            raise AssertionError(f"expected non-temp ASCII fallback root kind, got {root_kind}")
        if not data.get("ascii") or not data.get("exists") or not old_ws or not Path(old_ws).is_dir():
            raise AssertionError(f"invalid workspace record {data}")
        if any(ord(c) > 127 for c in old_ws) or not Path(old_ws).is_dir():
            raise AssertionError(f"workspace path not ASCII/existing: {old_ws}")
        # Check DACL SDDL directly through Win32 (language-neutral SIDs).
        sddl = _sddl(Path(old_ws))
        if "D:P" not in sddl:
            raise AssertionError(f"workspace DACL not protected: sddl={sddl[:200]}")
        if "S-1-1-0" in sddl or "S-1-5-32-545" in sddl or "S-1-5-11" in sddl:
            raise AssertionError(f"workspace DACL exposes broad principals: {sddl}")
        current_user = ("S-1-5-21-" in sddl) or (";LA)" in sddl)  # LA = built-in local Administrator account
        if not (";SY)" in sddl or "S-1-5-18" in sddl) or not current_user:
            raise AssertionError(f"workspace DACL lacks SYSTEM/current-user SID: {sddl}")
    finally:
        _kill_process(p1)

    # Abrupt holder keeps workspace behind; simulate old orphan and recover it on next staging.
    foreign = Path(root) / "foreign-keep-marker"
    try:
        if old_ws and Path(old_ws).exists():
            old_time = time.time() - 7200
            os.utime(old_ws, (old_time, old_time))
            foreign.mkdir(exist_ok=True)
            out2 = work / "holder2.json"
            p2 = subprocess.Popen([str(actual_app), "--staging-holder-test", str(out2), "2"],
                                  cwd=str(ctx.app_root), env=ctx.env(env_extra),
                                  stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
            _wait_file(out2, p2)
            if Path(old_ws).exists():
                raise AssertionError("old orphan workspace was not recovered")
            if not foreign.is_dir():
                raise AssertionError("foreign directory inside root was removed")
            p2.wait(timeout=15)
            data2 = json.loads(out2.read_text(encoding="utf-8"))
            ws2 = data2.get("workspace", "")
            if ws2 and Path(ws2).exists():
                raise AssertionError("holder workspace not cleaned on normal exit")
            return f"root_kind={root_kind} ACL protected; orphan recovered; foreign preserved"
        raise AssertionError("old workspace vanished before orphan test")
    finally:
        if foreign.exists():
            try:
                shutil.rmtree(foreign, ignore_errors=True)
            except Exception:
                pass
        if old_ws and Path(old_ws).exists():
            try:
                shutil.rmtree(old_ws, ignore_errors=True)
            except Exception:
                pass


@common.test("p05_security_job_object_kills_abandoned_child", "security", "Abrupt app termination kills job-assigned external child process", 90)
def job_abandoned_child(ctx):
    work = ctx.test_dir("p05_job_holder")
    out = work / "holder.json"
    actual_app = ctx.app_root / "app/DiscForge-CHD.exe"
    p = subprocess.Popen([str(actual_app), "--job-holder-test", str(out), "30"],
                         cwd=str(ctx.app_root), env=ctx.env(), stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
    child_pid = 0
    try:
        _wait_file(out, p)
        data = json.loads(out.read_text(encoding="utf-8"))
        child_pid = int(data.get("child_pid", 0))
        if not data.get("assigned") or child_pid <= 0:
            raise AssertionError(f"job assignment failed: {data}")
        if not _pid_alive(child_pid):
            raise AssertionError("holder child did not remain alive")
    finally:
        _kill_process(p)
    deadline = time.time() + 8
    while time.time() < deadline and _pid_alive(child_pid):
        time.sleep(0.1)
    if _pid_alive(child_pid):
        try:
            subprocess.run(["taskkill.exe", "/PID", str(child_pid), "/F"], capture_output=True, timeout=10)
        except Exception:
            pass
        raise AssertionError(f"child {child_pid} remained alive after abrupt app termination")
    return f"child_pid={child_pid} terminated with job owner"


@common.test("p05_security_preferences_atomic_concurrent_merge", "security", "Atomic preferences valid after concurrent writers", 60)
def prefs_concurrent_security(ctx):
    return _resilience_case(ctx, "preferences_concurrent")


@common.test("p05_security_temp_recovery_stale_native_and_originals", "security", "Stale owned native-* temp is recovered after crash; originals preserved", 180)
def temp_recovery(ctx):
    work = ctx.test_dir("p05_temp_recovery")
    inp, out = work / "input", work / "output"
    inp.mkdir(parents=True)
    out.mkdir(parents=True)
    iso = inp / "SLUS-00001.iso"
    shutil.copyfile(ctx.fixtures / "small/ps1.iso", iso)
    before = common.sha256(iso)
    stale = inp / "temp" / "native-deadbeef" / "disc-1"
    stale.mkdir(parents=True)
    (stale / "leftover.tmp").write_text("stale", encoding="utf-8")
    cp = ctx.run_app(["--run-test", inp, out, "PS1"], timeout=120)
    outs = sorted(out.glob("*.chd"))
    if cp.returncode != 0 or len(outs) != 1:
        raise AssertionError(f"rc={cp.returncode} outs={len(outs)}")
    if stale.exists():
        raise AssertionError("stale native temp directory not recovered")
    if not iso.exists() or common.sha256(iso) != before:
        raise AssertionError("original changed")
    return "stale native-* removed; output verified; original unchanged"


def _fault_conversion(ctx, test_id: str, fault: str):
    work = ctx.test_dir(test_id)
    inp = work / "input" / "Unicode ção 日本語 🚀"
    out = work / "output" / "Unicode ção 日本語 🚀"
    inp.mkdir(parents=True)
    out.mkdir(parents=True)
    iso = inp / "SLUS-00001.iso"
    shutil.copyfile(ctx.fixtures / "small/ps1.iso", iso)
    before = common.sha256(iso)
    cp = ctx.run_app(["--run-test", inp, out, "PS1"], timeout=120, env_extra={"CHDOPT_TEST_FAULT": fault})
    chds = list(out.glob("*.chd"))
    pending = list(out.glob(".*.tmp")) + list(out.glob(".chdopt-*"))
    temp = inp / "temp"
    native = [p.name for p in temp.iterdir() if p.name.startswith("native-")] if temp.exists() else []
    if cp.returncode == 0 or chds or pending:
        raise AssertionError(f"fault {fault}: rc={cp.returncode} chds={len(chds)} pending={pending}")
    if not iso.exists() or common.sha256(iso) != before:
        raise AssertionError("original input changed under simulated fault")
    if native:
        raise AssertionError(f"temp leftovers after fault: {native}")
    log = (inp / "app-test.log").read_text(encoding="utf-8", errors="replace") if (inp / "app-test.log").exists() else ""
    if "ERROR:" not in log and "not enough space" not in log.lower() and "simulated" not in log.lower():
        raise AssertionError("failure not reported in app-test.log")
    return f"fault={fault} original preserved; no partial output; temp cleaned"


@common.test("p05_security_disk_full_staging_preserves_original", "security", "Controlled disk-full staging failure preserves originals and cleans partial outputs", 180)
def disk_full_staging(ctx):
    return _fault_conversion(ctx, "p05_disk_full", "disk-full")


@common.test("p05_security_write_failure_staging_preserves_original", "security", "Controlled write failure during staging commit preserves originals", 180)
def write_failure_staging(ctx):
    return _fault_conversion(ctx, "p05_write_failure", "write-failure")


@common.test("p05_security_concurrent_processes_staging_and_cache", "security", "Two app processes concurrently stage/probe shared cache safely", 240)
def concurrent_processes(ctx):
    base = ctx.test_dir("p05_concurrent")
    procs = []
    for i in range(2):
        inp = base / f"in{i}" / "Unicode ção 🚀"
        out = base / f"out{i}" / "Unicode ção 🚀"
        inp.mkdir(parents=True)
        out.mkdir(parents=True)
        shutil.copyfile(ctx.fixtures / "small/ps1.iso", inp / "SLUS-00001.iso")
        p = subprocess.Popen([str(ctx.app), "--run-test", str(inp), str(out), "PS1"],
                             cwd=str(ctx.app_root), env=ctx.env(extra={"CHDOPT_TEST_FAULT": ""}),
                             stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
        procs.append((p, inp, out))
    for p, inp, out in procs:
        try:
            out_text, _ = p.communicate(timeout=180)
        except subprocess.TimeoutExpired:
            _kill_process(p)
            raise AssertionError("concurrent process timed out")
        chds = sorted(out.glob("*.chd"))
        if p.returncode != 0 or len(chds) != 1:
            raise AssertionError(f"concurrent rc={p.returncode} chds={len(chds)} out={out_text[-300:]}")
        if int.from_bytes(chds[0].read_bytes()[12:16], "big") != 5:
            raise AssertionError("concurrent output not CHD v5")
    cache_dir = ctx.pinned_cache_dir()
    if not cache_dir or any(common.sha256(cache_dir / n) != h for n, h in common.PINNED_BINARIES.items()):
        raise AssertionError("shared cache corrupted after concurrent staging")
    return "two concurrent conversions succeeded; pinned cache intact"


@common.test("p05_security_symlink_junction_rejected", "security", "Directory junction input is rejected before writes; target untouched", 90)
def junction_rejected(ctx):
    work = ctx.test_dir("p05_junction")
    target = work / "target"
    target.mkdir()
    shutil.copyfile(ctx.fixtures / "small/ps1.iso", target / "SLUS-00001.iso")
    link = work / "junction"
    cp = subprocess.run(["cmd.exe", "/c", "mklink", "/J", str(link), str(target)],
                        capture_output=True, text=True, timeout=30)
    if cp.returncode != 0 or not link.exists():
        raise common.TestBlocked(f"junction creation unavailable: {cp.stdout[-200:]}")
    out = work / "output"
    out.mkdir()
    before = common.sha256(target / "SLUS-00001.iso")
    cp = ctx.run_app(["--run-test", link, out, "PS1"], timeout=90)
    chds = list(out.glob("*.chd"))
    try:
        if cp.returncode == 0 or chds:
            raise AssertionError(f"junction accepted rc={cp.returncode} chds={len(chds)}")
        if common.sha256(target / "SLUS-00001.iso") != before:
            raise AssertionError("junction target modified")
    finally:
        try:
            subprocess.run(["cmd.exe", "/c", "rmdir", str(link)], capture_output=True, timeout=20)
        except Exception:
            pass
    return "junction rejected; target preserved"
