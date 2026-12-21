"""Non-intrusive Windows test launcher: runs GUI processes on a private desktop.

Windows created on a desktop other than the active input desktop are not shown
on the user's screen, never move the pointer and never take keyboard focus from
the user's applications. The desktop is destroyed after the child exits.
"""
from __future__ import annotations

import ctypes
import os
import subprocess
import time
import uuid
from ctypes import wintypes
from pathlib import Path

user32 = ctypes.WinDLL("user32", use_last_error=True)
kernel32 = ctypes.WinDLL("kernel32", use_last_error=True)

DESKTOP_ALL_ACCESS = 0x000F01FF
CREATE_UNICODE_ENVIRONMENT = 0x00000400
CREATE_NO_WINDOW = 0x08000000
STARTF_USESHOWWINDOW = 0x00000001
SW_SHOWNORMAL = 1
WAIT_OBJECT_0 = 0
WAIT_TIMEOUT = 0x102
INFINITE = 0xFFFFFFFF


class STARTUPINFOW(ctypes.Structure):
    _fields_ = [
        ("cb", wintypes.DWORD),
        ("lpReserved", wintypes.LPWSTR),
        ("lpDesktop", wintypes.LPWSTR),
        ("lpTitle", wintypes.LPWSTR),
        ("dwX", wintypes.DWORD),
        ("dwY", wintypes.DWORD),
        ("dwXSize", wintypes.DWORD),
        ("dwYSize", wintypes.DWORD),
        ("dwXCountChars", wintypes.DWORD),
        ("dwYCountChars", wintypes.DWORD),
        ("dwFillAttribute", wintypes.DWORD),
        ("dwFlags", wintypes.DWORD),
        ("wShowWindow", wintypes.WORD),
        ("cbReserved2", wintypes.WORD),
        ("lpReserved2", ctypes.POINTER(wintypes.BYTE)),
        ("hStdInput", wintypes.HANDLE),
        ("hStdOutput", wintypes.HANDLE),
        ("hStdError", wintypes.HANDLE),
    ]


class PROCESS_INFORMATION(ctypes.Structure):
    _fields_ = [
        ("hProcess", wintypes.HANDLE),
        ("hThread", wintypes.HANDLE),
        ("dwProcessId", wintypes.DWORD),
        ("dwThreadId", wintypes.DWORD),
    ]


user32.CreateDesktopW.argtypes = [wintypes.LPCWSTR, wintypes.LPCWSTR, ctypes.c_void_p,
                                  wintypes.DWORD, wintypes.DWORD, ctypes.c_void_p]
user32.CreateDesktopW.restype = wintypes.HANDLE
user32.CloseDesktop.argtypes = [wintypes.HANDLE]
user32.CloseDesktop.restype = wintypes.BOOL
kernel32.CreateProcessW.argtypes = [
    wintypes.LPCWSTR, wintypes.LPWSTR, ctypes.c_void_p, ctypes.c_void_p,
    wintypes.BOOL, wintypes.DWORD, ctypes.c_void_p, wintypes.LPCWSTR,
    ctypes.POINTER(STARTUPINFOW), ctypes.POINTER(PROCESS_INFORMATION),
]
kernel32.CreateProcessW.restype = wintypes.BOOL
kernel32.WaitForSingleObject.argtypes = [wintypes.HANDLE, wintypes.DWORD]
kernel32.WaitForSingleObject.restype = wintypes.DWORD
kernel32.GetExitCodeProcess.argtypes = [wintypes.HANDLE, ctypes.POINTER(wintypes.DWORD)]
kernel32.GetExitCodeProcess.restype = wintypes.BOOL
kernel32.TerminateProcess.argtypes = [wintypes.HANDLE, wintypes.UINT]
kernel32.TerminateProcess.restype = wintypes.BOOL
kernel32.CloseHandle.argtypes = [wintypes.HANDLE]
kernel32.CloseHandle.restype = wintypes.BOOL


def _env_block(env: dict[str, str]) -> ctypes.Array:
    items = sorted(env.items(), key=lambda kv: kv[0].upper())
    text = "".join(f"{k}={v}\0" for k, v in items) + "\0"
    return ctypes.create_unicode_buffer(text, len(text))


def _kill_tree(pid: int):
    try:
        subprocess.run(["taskkill.exe", "/PID", str(pid), "/T", "/F"],
                       capture_output=True, timeout=20)
    except Exception:
        pass


def run_on_isolated_desktop(exe: str | Path, args: list[str] | None = None, *,
                            cwd: str | Path | None = None, env: dict | None = None,
                            timeout: int = 180) -> int:
    """Run exe on a fresh hidden desktop and return its exit code.

    The process never touches the active input desktop. All handles/desktops are
    released before returning; timeouts terminate the whole process tree.
    """
    exe = str(Path(exe).resolve())
    args = [str(a) for a in (args or [])]
    desktop_name = f"DiscForgeTest-{os.getpid()}-{uuid.uuid4().hex[:10]}"
    hdesk = user32.CreateDesktopW(desktop_name, None, None, 0, DESKTOP_ALL_ACCESS, None)
    if not hdesk:
        raise OSError(ctypes.get_last_error(), "CreateDesktopW failed")
    pi = PROCESS_INFORMATION()
    try:
        si = STARTUPINFOW()
        si.cb = ctypes.sizeof(STARTUPINFOW)
        si.lpDesktop = desktop_name
        si.dwFlags = STARTF_USESHOWWINDOW
        si.wShowWindow = SW_SHOWNORMAL
        command_line = subprocess.list2cmdline([exe] + args)
        cmd_buf = ctypes.create_unicode_buffer(command_line)
        environment = _env_block(env if env is not None else os.environ.copy())
        created = kernel32.CreateProcessW(
            exe, cmd_buf, None, None, False,
            CREATE_UNICODE_ENVIRONMENT | CREATE_NO_WINDOW,
            ctypes.cast(environment, ctypes.c_void_p),
            str(Path(cwd).resolve()) if cwd else str(Path(exe).parent),
            ctypes.byref(si), ctypes.byref(pi),
        )
        if not created:
            raise OSError(ctypes.get_last_error(), "CreateProcessW failed")
        try:
            wait = kernel32.WaitForSingleObject(pi.hProcess, int(timeout * 1000))
            if wait == WAIT_TIMEOUT:
                _kill_tree(pi.dwProcessId)
                kernel32.WaitForSingleObject(pi.hProcess, 10000)
                raise subprocess.TimeoutExpired(command_line, timeout)
            code = wintypes.DWORD(1)
            kernel32.GetExitCodeProcess(pi.hProcess, ctypes.byref(code))
            return int(code.value)
        finally:
            if pi.hThread:
                kernel32.CloseHandle(pi.hThread)
            if pi.hProcess:
                kernel32.CloseHandle(pi.hProcess)
    finally:
        if hdesk:
            user32.CloseDesktop(hdesk)


def resolve_shortcut(lnk: str | Path) -> dict:
    """Resolve a Windows .lnk through WScript.Shell without launching it."""
    lnk = str(Path(lnk).resolve())
    script = (
        "$s=(New-Object -ComObject WScript.Shell).CreateShortcut($env:DF_LNK);"
        "Write-Output ('TARGET=' + $s.TargetPath);"
        "Write-Output ('ARGS=' + $s.Arguments);"
        "Write-Output ('WORKDIR=' + $s.WorkingDirectory);"
        "Write-Output ('ICON=' + $s.IconLocation)"
    )
    env = os.environ.copy()
    env["DF_LNK"] = lnk
    cp = subprocess.run(["powershell.exe", "-NoProfile", "-NonInteractive", "-Command", script],
                        capture_output=True, text=True, encoding="utf-8", errors="replace",
                        env=env, timeout=30)
    if cp.returncode != 0:
        raise RuntimeError(f"shortcut resolve failed: {cp.stderr[-400:]}")
    result = {}
    for line in cp.stdout.splitlines():
        if "=" in line:
            key, value = line.split("=", 1)
            result[key.strip()] = value.strip()
    return {
        "path": lnk,
        "target": result.get("TARGET", ""),
        "args": result.get("ARGS", ""),
        "working_directory": result.get("WORKDIR", ""),
        "icon": result.get("ICON", ""),
    }
