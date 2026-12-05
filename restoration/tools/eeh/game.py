"""Launch the game under test, capture evidence, always shut it down."""
import ctypes
import ctypes.wintypes as wt
import shutil
import subprocess
import time
from pathlib import Path

import psutil

from . import paths

user32 = ctypes.windll.user32


def running_instances():
    return [p for p in psutil.process_iter(["name", "exe"])
            if (p.info["name"] or "").lower() == "epic.exe"]


def main_window(pid):
    found = []

    @ctypes.WINFUNCTYPE(wt.BOOL, wt.HWND, wt.LPARAM)
    def cb(hwnd, _):
        owner = wt.DWORD()
        user32.GetWindowThreadProcessId(hwnd, ctypes.byref(owner))
        if owner.value == pid and user32.IsWindowVisible(hwnd):
            found.append(hwnd)
        return True

    user32.EnumWindows(cb, 0)
    return found[0] if found else None


def _text(hwnd):
    buf = ctypes.create_unicode_buffer(256)
    user32.GetWindowTextW(hwnd, buf, 256)
    return buf.value


def dismiss_config_dialog(pid):
    """Unity 4's 'Configuration' launcher dialog appears on first launch (no saved
    resolution prefs). Press its Play! button. Returns True if it was found."""
    hits = []

    @ctypes.WINFUNCTYPE(wt.BOOL, wt.HWND, wt.LPARAM)
    def top(hwnd, _):
        owner = wt.DWORD()
        user32.GetWindowThreadProcessId(hwnd, ctypes.byref(owner))
        if owner.value == pid and _text(hwnd).endswith("Configuration"):
            hits.append(hwnd)
        return True

    user32.EnumWindows(top, 0)
    for dlg in hits:
        buttons = []

        @ctypes.WINFUNCTYPE(wt.BOOL, wt.HWND, wt.LPARAM)
        def child(hwnd, _):
            if _text(hwnd).replace("&", "") == "Play!":
                buttons.append(hwnd)
            return True

        user32.EnumChildWindows(dlg, child, 0)
        for b in buttons:
            user32.SendMessageW(b, 0x00F5, 0, 0)       # BM_CLICK
            return True
    return False


def screenshot(pid, dest: Path):
    from PIL import ImageGrab
    hwnd = main_window(pid)
    if not hwnd:
        return None
    r = wt.RECT()
    user32.GetWindowRect(hwnd, ctypes.byref(r))
    if r.right - r.left < 50:
        return None
    ImageGrab.grab(bbox=(r.left, r.top, r.right, r.bottom), all_screens=True).save(dest)
    return dest


RESHADE = paths.GAME / "d3d9.dll"                       # optional enhancement, not a game file
RESHADE_OFF = paths.GAME / "d3d9.dll.eeh-disabled"


def set_reshade(enabled: bool):
    """Reversible: rename ReShade's proxy DLL out of the way (or back)."""
    if enabled and RESHADE_OFF.exists() and not RESHADE.exists():
        RESHADE_OFF.rename(RESHADE)
    elif not enabled and RESHADE.exists():
        RESHADE.rename(RESHADE_OFF)


def run(run_dir: Path, seconds=60, width=1280, height=720, shots=(), extra_args=(), done_file: Path = None,
        kill_on_done=False):
    """Run epic.exe windowed for `seconds`. Returns a dict of what happened.

    shots: seconds-from-start at which to grab a window screenshot.
    done_file: stop as soon as this file appears (then give the game 40 s to quit gracefully).
    kill_on_done: instead, hard-kill the process the moment done_file appears (TerminateProcess:
        no OnApplicationQuit, no flush) - the save must already be on disk by then.
    """
    if running_instances():
        raise RuntimeError("epic.exe is already running - close it before automated tests")
    run_dir.mkdir(parents=True, exist_ok=True)
    args = [str(paths.EXE), "-screen-fullscreen", "0", "-screen-width", str(width),
            "-screen-height", str(height), *extra_args]
    t0 = time.time()
    proc = subprocess.Popen(args, cwd=str(paths.GAME))
    exit_code, taken, dialog, remote, quit_seconds = None, [], False, set(), None
    steam_running = any((p.info["name"] or "").lower() == "steam.exe" for p in psutil.process_iter(["name"]))
    pending = sorted(shots)
    try:
        while time.time() - t0 < seconds:
            if proc.poll() is not None:
                exit_code = proc.returncode
                if done_file is not None and done_file.exists():
                    quit_seconds = 0.5       # quit within one poll interval of finishing
                break
            if done_file is not None and done_file.exists() and kill_on_done:
                proc.kill()
                proc.wait(15)
                exit_code = "killed"
                break
            if done_file is not None and done_file.exists():
                tq = time.time()
                try:
                    proc.wait(40)            # scenario ended with 'quit': let OnApplicationQuit save
                    quit_seconds = round(time.time() - tq, 1)
                except subprocess.TimeoutExpired:
                    pass
                exit_code = proc.poll()
                break
            if not dialog and time.time() - t0 < 30:
                dialog = dismiss_config_dialog(proc.pid)
            try:   # evidence for "offline": every non-loopback connection the game opens
                for c in psutil.Process(proc.pid).net_connections(kind="inet"):
                    if c.raddr and not c.raddr.ip.startswith(("127.", "::1")):
                        remote.add(f"{c.raddr.ip}:{c.raddr.port}/{c.status}")
            except psutil.Error:
                pass
            if pending and time.time() - t0 >= pending[0]:
                s = pending.pop(0)
                p = screenshot(proc.pid, run_dir / f"shot_{int(s):03d}s.png")
                if p:
                    taken.append(p.name)
            time.sleep(0.5)
    finally:
        alive = proc.poll() is None
        if alive:
            proc.kill()
            proc.wait(15)
    elapsed = round(time.time() - t0, 1)
    time.sleep(1.0)
    if paths.OUTPUT_LOG.exists():
        shutil.copy2(paths.OUTPUT_LOG, run_dir / "output_log.txt")
    return {"elapsed_s": elapsed, "exited_early": exit_code is not None, "config_dialog_dismissed": dialog,
            "exit_code": exit_code, "screenshots": taken,
            "steam_running": steam_running, "remote_connections": sorted(remote),
            "exited_by_itself_after_done_s": quit_seconds}
