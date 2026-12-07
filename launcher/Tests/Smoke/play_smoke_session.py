# FILE: launcher/Tests/Smoke/play_smoke_session.py
# WHAT: The game-session half of the Phase 4 smoke: the install's own epic.exe checked by its image path (and hard-killed only through that checked handle), the game's windows (WM_CLOSE to its own window), the fake test game's events, the eeh-core play child with its JSON lines read as they come and stdin kept open for force-quit, the protocol check of a play run (progress, then session starting, running, exited, then one result), and what the smoke does while a game runs (the Unity dialog pressed by the launcher or by game.py's dismiss_config_dialog, a close with the force-quit fallback, a hard kill, a force-quit).
# ROLE: smoke
# TALKS TO: launcher/Tests/Smoke/inspection_smoke.py, launcher/Cli/Program.cs, launcher/Cli/StandardInputListener.cs, launcher/Tests/FakeGame/FakeGameProgram.cs, restoration/tools/eeh/game.py
# EDIT HERE: SECONDS (every wait of the smoke); the close policy is close_game. Imported by launcher/Tests/Smoke/play_smoke.py; it starts and stops nothing on its own.

# ===== 1. SETUP: imports, settings, connections, tools =====
import ctypes
import json
import os
import queue
import subprocess
import threading
import time
from ctypes import wintypes

import inspection_smoke as inspection
SECONDS = {"running": 180, "dialog": 30, "window": 60, "settle_real": 20, "close_fake": 15, "close_real": 60, "result": 30, "end": 15, "fake_lifetime": 120}
WINDOW_CLOSE, PROCESS_ACCESS, STILL_RUNNING, HARD_KILL_CODE = 0x0010, 0x1000 | 0x0001 | 0x00100000, 0x102, 1
USER = ctypes.WinDLL("user32", use_last_error=True)
KERNEL = ctypes.WinDLL("kernel32", use_last_error=True)
WINDOW_CALLBACK = ctypes.WINFUNCTYPE(wintypes.BOOL, wintypes.HWND, wintypes.LPARAM)
USER.EnumWindows.argtypes = [WINDOW_CALLBACK, wintypes.LPARAM]
USER.PostMessageW.argtypes = [wintypes.HWND, wintypes.UINT, wintypes.WPARAM, wintypes.LPARAM]
USER.GetWindowThreadProcessId.argtypes = [wintypes.HWND, ctypes.POINTER(wintypes.DWORD)]
USER.IsWindowVisible.argtypes = [wintypes.HWND]
USER.GetWindowTextW.argtypes = [wintypes.HWND, wintypes.LPWSTR, ctypes.c_int]
KERNEL.OpenProcess.restype = wintypes.HANDLE
KERNEL.OpenProcess.argtypes = [wintypes.DWORD, wintypes.BOOL, wintypes.DWORD]
KERNEL.QueryFullProcessImageNameW.argtypes = [wintypes.HANDLE, wintypes.DWORD, wintypes.LPWSTR, ctypes.POINTER(wintypes.DWORD)]
KERNEL.WaitForSingleObject.argtypes = [wintypes.HANDLE, wintypes.DWORD]
KERNEL.TerminateProcess.argtypes = [wintypes.HANDLE, wintypes.UINT]
KERNEL.CloseHandle.argtypes = [wintypes.HANDLE]


# ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
# ----- the game process and its windows: only the install's own epic.exe, checked by its image path on the handle that ends it -----
def open_own_game(context, process_id):
    handle = KERNEL.OpenProcess(PROCESS_ACCESS, False, process_id or 0)
    if not handle:
        return None
    size, text = wintypes.DWORD(1024), ctypes.create_unicode_buffer(1024)
    image = text.value if KERNEL.QueryFullProcessImageNameW(handle, 0, text, ctypes.byref(size)) else ""
    if os.path.normcase(image) == os.path.normcase(str(context["install"] / "epic.exe")) and KERNEL.WaitForSingleObject(handle, 0) == STILL_RUNNING:
        return handle
    KERNEL.CloseHandle(handle)
    return None


def is_own_game(context, process_id):
    handle = open_own_game(context, process_id)
    if handle:
        KERNEL.CloseHandle(handle)
    return bool(handle)


def stop_own_game(context, process_id):
    # A hard kill (exit code 1, like taskkill /F) through the handle whose image path was just checked, so a reused process id is never hit.
    handle = open_own_game(context, process_id)
    if not handle:
        return False
    try:
        return bool(KERNEL.TerminateProcess(handle, HARD_KILL_CODE)) and KERNEL.WaitForSingleObject(handle, 15000) == 0
    finally:
        KERNEL.CloseHandle(handle)


def game_window(process_id):
    shown = []

    def visit(handle, _):
        owner, text = wintypes.DWORD(), ctypes.create_unicode_buffer(256)
        USER.GetWindowThreadProcessId(handle, ctypes.byref(owner))
        if owner.value == process_id and USER.IsWindowVisible(handle) and USER.GetWindowTextW(handle, text, 256):
            shown.append((handle, text.value))
        return True
    USER.EnumWindows(WINDOW_CALLBACK(visit), 0)
    if any(title.endswith("Configuration") for _, title in shown):
        return None
    return shown[0][0] if shown else None


def wait_for(check, seconds, pause=0.25):
    deadline = time.monotonic() + seconds
    while time.monotonic() < deadline:
        found = check()
        if found:
            return found
        time.sleep(pause)
    return check()


def fake_events(context, process_id=None, name=None):
    file = context["install"] / "fake_game_events.jsonl"
    rows = [json.loads(line) for line in file.read_text(encoding="utf-8").splitlines() if line.strip()] if file.is_file() else []
    return [row for row in rows if process_id in (None, row.get("processId")) and name in (None, row.get("event"))]


def wait_event(context, name, process_id, seconds):
    return wait_for(lambda: fake_events(context, process_id, name), seconds)


# ----- eeh-core play: its own reader of the JSON lines as they come, stdin kept open for force-quit -----
def read_lines(stream, session):
    for text in stream:
        try:
            line = json.loads(text)
        except ValueError:
            session["unreadable"].append(text.strip()[:80])
            continue
        session["lines"].append(line)
        session["queue"].put(line)
    session["done"] = True
    session["queue"].put(None)


def start_play(context, arguments):
    command = [str(context["cli"]), "play", "--json-args", json.dumps(arguments)]
    child = subprocess.Popen(command, stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, encoding="utf-8", env=context["environment"])
    session = {"child": child, "lines": [], "unreadable": [], "stderr": [], "queue": queue.Queue(), "started": time.monotonic()}
    threading.Thread(target=read_lines, args=(child.stdout, session), daemon=True).start()
    threading.Thread(target=lambda: session["stderr"].extend(child.stderr), daemon=True).start()
    context["play"], context["commands"] = session, context["commands"] + ["play"]
    return session


def next_session(session, state, seconds):
    deadline = time.monotonic() + seconds
    while time.monotonic() < deadline:
        try:
            line = session["queue"].get(timeout=max(0.05, deadline - time.monotonic()))
        except queue.Empty:
            return None
        if line is None:
            session["queue"].put(None)
            return None
        if line.get("type") == "session" and line.get("state") == state:
            return line
    return None


def send_force_quit(session):
    try:
        session["child"].stdin.write("force-quit\n")
        session["child"].stdin.flush()
        return True
    except (OSError, ValueError):
        return False


def finish_play(session, seconds):
    try:
        session["child"].wait(seconds)
    except subprocess.TimeoutExpired:
        return None
    wait_for(lambda: session.get("done"), 10)
    return {"command": "play", "lines": [line for line in session["lines"] if line.get("type") != "session"], "unreadable": session["unreadable"],
            "exit": session["child"].returncode, "stderr": "".join(session["stderr"]).strip(), "seconds": round(time.monotonic() - session["started"], 2)}


def play_problems(session, run, expect_ok, started):
    if run is None:
        return ["play: eeh-core did not end in time"]
    problems, types = inspection.protocol_problems(run, expect_ok), [line.get("type") for line in session["lines"]]
    problems += [f"play: a line of type {kind}" for kind in sorted(set(map(str, types)) - {"progress", "session", "result"})]
    first_session = types.index("session") if "session" in types else len(types)
    if "progress" in types[first_session:]:
        problems.append("play: a progress line came after the first session line")
    states = [line.get("state") for line in session["lines"] if line.get("type") == "session"]
    if states != (["starting", "running", "exited"] if started else []):
        problems.append(f"play: session lines {states}")
    return problems


def run_play(context, arguments, while_running=None, expect_ok=True):
    # Starts play; with while_running, waits for the running line, checks the reported process is the install's epic.exe and hands it over.
    session = start_play(context, arguments)
    if while_running:
        running = next_session(session, "running", SECONDS["running"]) or {}
        context["seen"].append(running.get("processId"))
        if not is_own_game(context, running.get("processId")):
            return {}, [f"play: no running line, or process {running.get('processId')} is not {context['install'] / 'epic.exe'}"]
        problems = while_running(session, running["processId"])
        if problems:
            return {}, problems
    run = finish_play(session, SECONDS["result"] if while_running else SECONDS["running"])
    result = next((line for line in reversed(session["lines"]) if line.get("type") == "result"), {})
    return result, play_problems(session, run, expect_ok, bool(while_running))


def error_code(result):
    return (result.get("error") or {}).get("code")


# ----- what the smoke does while the game runs -----
def dialog_pressed(context, process_id, by_caller):
    if by_caller and not wait_for(lambda: context["game"].dismiss_config_dialog(process_id), SECONDS["dialog"], 0.5):
        return [f"game.py dismiss_config_dialog found no dialog of process {process_id} within {SECONDS['dialog']} s"]
    if not context["real"] and not wait_event(context, "play-clicked", process_id, SECONDS["dialog"] + 5):
        return [f"the fake game's Play! was not pressed (no play-clicked event for {process_id})"]
    return []


def game_ready(context, process_id):
    window = wait_for(lambda: game_window(process_id), SECONDS["window"])
    if not window:
        return None
    if context["real"]:
        time.sleep(SECONDS["settle_real"])
        return game_window(process_id) or window
    return window if wait_event(context, "save-touched", process_id, 10) else None


def close_game(context, session, process_id):
    # The same close in both modes: WM_CLOSE to the game's own window; past the time limit a force-quit line, recorded (Unity did not quit gracefully).
    window = game_ready(context, process_id)
    if not window:
        return [f"no game window of process {process_id} (or no save touch by the fake) within {SECONDS['window']} s"]
    if context["inject"] == "launcher-death":
        session["child"].kill()
        session["child"].wait(10)
        raise RuntimeError("injected: eeh-core play was killed while the game ran (a launcher that dies mid-session)")
    USER.PostMessageW(window, WINDOW_CLOSE, 0, 0)
    seconds = SECONDS["close_real" if context["real"] else "close_fake"]
    if next_session(session, "exited", seconds) is None:
        session["forced"] = send_force_quit(session)
        context["late"].append(f"the game did not quit within {seconds} s of WM_CLOSE: force-quit was sent, so it did not quit gracefully")
        next_session(session, "exited", SECONDS["result"])
    return []


def kill_game(context, session, process_id):
    if not game_ready(context, process_id) or not stop_own_game(context, process_id):
        return [f"could not hard-kill the game process {process_id}"]
    return [] if next_session(session, "exited", SECONDS["result"]) else ["play: no exited line after the hard kill"]


def force_quit_game(context, session, process_id):
    if not game_ready(context, process_id) or not send_force_quit(session):
        return [f"could not send force-quit for the game process {process_id}"]
    return [] if next_session(session, "exited", SECONDS["result"]) else ["play: no exited line after force-quit"]


# ===== 3. RUN: what executes when this file is used =====
# (none: imported by launcher/Tests/Smoke/play_smoke.py)
