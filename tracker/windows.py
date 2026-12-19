import ctypes as ct
import sys
import shutil
import subprocess
from contextlib import contextmanager
from pathlib import Path

import psutil
import win32api
import win32event
import win32gui
import win32process
import win32security
import winerror

from .ledger import Sample
from .rules import eligible, identify

ROOT = Path(__file__).resolve().parents[1]
USER = ct.windll.user32
USER.OpenInputDesktop.restype = ct.c_void_p
USER.CloseDesktop.argtypes = [ct.c_void_p]


class LastInput(ct.Structure):
    _fields_ = [("cbSize", ct.c_uint), ("dwTime", ct.c_uint)]


def idle_ms():
    data = LastInput(ct.sizeof(LastInput), 0)
    if not USER.GetLastInputInfo(ct.byref(data)):
        return 2**32
    return (ct.windll.kernel32.GetTickCount() - data.dwTime) & 0xffffffff


def locked():
    desktop = USER.OpenInputDesktop(0, False, 0x0100)  # DESKTOP_SWITCHDESKTOP
    if not desktop:
        return True
    USER.CloseDesktop(desktop)
    return False


def sample(settings, sound):
    aliases = settings["aliases"]
    wanted = set(settings["allowlist"])
    running = set()
    if wanted:
        for proc in psutil.process_iter(["name"]):
            exe = proc.info["name"] or ""
            key = identify(exe, aliases)
            if key in wanted and eligible(exe, aliases):
                running.add(key)
    app = ""
    is_locked = locked()
    if not is_locked:
        try:
            hwnd = win32gui.GetForegroundWindow()
            if hwnd:
                pid = win32process.GetWindowThreadProcessId(hwnd)[1]
                exe = psutil.Process(pid).name()
                if exe.casefold() not in {"lockapp.exe", "logonui.exe"}:
                    app = identify(exe, aliases)
        except (psutil.Error, win32gui.error, OSError):
            pass
    return Sample(app, idle_ms(), {identify(k, aliases) for k in sound}, running, is_locked)


def user_sid():
    token = win32security.OpenProcessToken(win32api.GetCurrentProcess(), 8)
    return win32security.ConvertSidToStringSid(
        win32security.GetTokenInformation(token, win32security.TokenUser)[0])


@contextmanager
def instance(name):
    handle = win32event.CreateMutex(None, False, "Global\\" + name)
    try:
        yield win32api.GetLastError() != winerror.ERROR_ALREADY_EXISTS
    finally:
        handle.Close()


def startup_path():
    from win32com.shell import shell, shellcon
    return Path(shell.SHGetFolderPath(0, shellcon.CSIDL_STARTUP, 0, 0)) / "ActivityTracker.lnk"


def startup(enable, path=None):
    path = path or startup_path()
    if not enable:
        path.unlink(missing_ok=True)
        return
    import pythoncom
    from win32com.shell import shell
    exe = Path(sys.executable).resolve()
    args = ["--service"]
    if not getattr(sys, "frozen", False):
        target = shutil.which("pythonw.exe", path=str(exe.parent))
        if not target or Path(target).resolve().parent != exe.parent:
            raise RuntimeError("找不到当前环境的无控制台解释器")
        exe = Path(target)
        args.insert(0, str(ROOT / "main.py"))
    initialized = ct.windll.ole32.CoInitializeEx(None, 2) in (0, 1)
    try:
        link = pythoncom.CoCreateInstance(shell.CLSID_ShellLink, None,
                                          pythoncom.CLSCTX_INPROC_SERVER, shell.IID_IShellLink)
        link.SetPath(str(exe))
        link.SetArguments(subprocess.list2cmdline(args))
        link.SetWorkingDirectory(str(exe.parent))
        link.QueryInterface(pythoncom.IID_IPersistFile).Save(str(path), True)
    finally:
        if initialized:
            ct.windll.ole32.CoUninitialize()
