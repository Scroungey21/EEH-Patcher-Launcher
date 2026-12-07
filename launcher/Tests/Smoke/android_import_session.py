# FILE: launcher/Tests/Smoke/android_import_session.py
# WHAT: The process and scratch half of the Phase 9a smoke (launcher/Tests/Smoke/android_import_smoke.py, which imports it): the cancel leg's eeh-core android-import child, read line by line with its stdin kept open so "cancel" is written once a pulling line shows progress (or the run stops there on purpose with --inject), and the end: a still-running child ended through its own Popen handle, every fake adb process this run started stopped only through a handle whose image path is the work folder's adb.exe, and --work emptied (and removed when the run made it).
# ROLE: smoke
# TALKS TO: launcher/Tests/Smoke/android_import_sources.py, launcher/Cli/Program.cs
# EDIT HERE: CANCEL_SECONDS (the longest wait for the cancel leg's lines) and the process access rights are the constants in SETUP.

# ===== 1. SETUP: imports, settings, connections, tools =====
import ctypes
import json
import os
import queue
import shutil
import subprocess
import sys
import threading
import time
from ctypes import wintypes

sys.dont_write_bytecode = True
import android_import_sources as sources

CANCEL_SECONDS = 90
KERNEL = ctypes.WinDLL("kernel32", use_last_error=True)
KERNEL.OpenProcess.restype = wintypes.HANDLE
KERNEL.OpenProcess.argtypes = [wintypes.DWORD, wintypes.BOOL, wintypes.DWORD]
KERNEL.QueryFullProcessImageNameW.argtypes = [wintypes.HANDLE, wintypes.DWORD, wintypes.LPWSTR, ctypes.POINTER(wintypes.DWORD)]
KERNEL.WaitForSingleObject.argtypes = [wintypes.HANDLE, wintypes.DWORD]
KERNEL.TerminateProcess.argtypes = [wintypes.HANDLE, wintypes.UINT]
KERNEL.CloseHandle.argtypes = [wintypes.HANDLE]
PROCESS_ACCESS = 0x0001 | 0x1000 | 0x00100000
STILL_RUNNING = 0x102


# ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
# ----- the cancel leg: an adb import with a slow fake pull, "cancel" written on stdin once pulling has started -----
def start_child(context, environment, arguments):
    command = [str(context["cli"]), "android-import", "--json-args", json.dumps(arguments)]
    child = subprocess.Popen(command, stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, encoding="utf-8", env=environment)
    context["children"].append(child)
    lines = queue.Queue()
    threading.Thread(target=lambda: [lines.put(text) for text in child.stdout] + [lines.put(None)], daemon=True).start()
    return child, lines


def is_pulling(text):
    try:
        line = json.loads(text)
    except ValueError:
        return False
    return line.get("step") == "pulling" and isinstance(line.get("done"), int) and line["done"] > 0


def read_and_cancel(context, child, lines):
    seen, sent, deadline = [], False, time.monotonic() + CANCEL_SECONDS
    while time.monotonic() < deadline:
        try:
            text = lines.get(timeout=1)
        except queue.Empty:
            continue
        if text is None:
            break
        seen.append(text)
        if not sent and is_pulling(text):
            if context["inject"]:
                raise RuntimeError("--inject stop-before-cancel: the run stops on purpose while eeh-core and the fake adb still run")
            child.stdin.write("cancel\n")
            child.stdin.flush()
            sent = True
    return seen, sent


def cancel_run(context, environment, arguments):
    started = time.monotonic()
    child, lines = start_child(context, environment, arguments)
    seen, sent = read_and_cancel(context, child, lines)
    child.wait(30)
    context["runs"] += 1
    parsed, unreadable = [], []
    for text in seen:
        try:
            parsed.append(json.loads(text))
        except ValueError:
            unreadable.append(text[:80])
    return {"command": "android-import", "lines": parsed, "unreadable": unreadable, "exit": child.returncode, "stderr": child.stderr.read().strip(),
            "seconds": round(time.monotonic() - started, 2), "sent": sent}


# ----- the end: stop only what this run started, delete everything it made in --work -----
def end_children(context):
    problems = []
    for child in context["children"]:
        if child.poll() is None:
            child.kill()
            child.wait(15)
            problems.append(f"eeh-core {child.pid} still ran: ended through its own Popen handle")
    return problems


def stop_if_own_fake(adb, process_id):
    handle = KERNEL.OpenProcess(PROCESS_ACCESS, False, process_id or 0)
    if not handle:
        return False
    try:
        size, text = wintypes.DWORD(1024), ctypes.create_unicode_buffer(1024)
        image = text.value if KERNEL.QueryFullProcessImageNameW(handle, 0, text, ctypes.byref(size)) else ""
        if os.path.normcase(image) != os.path.normcase(str(adb)) or KERNEL.WaitForSingleObject(handle, 0) != STILL_RUNNING:
            return False
        return bool(KERNEL.TerminateProcess(handle, 1)) and KERNEL.WaitForSingleObject(handle, 15000) == 0
    finally:
        KERNEL.CloseHandle(handle)


def stop_own_fakes(context):
    adb = context.get("adb")
    if not adb or not adb.is_file():
        return []
    started = dict.fromkeys(event.get("processId") for event in sources.fake_events(adb) if event.get("event") == "started")
    return [f"fake adb {process_id} ({adb}) still ran: stopped through its checked handle" for process_id in started if stop_if_own_fake(adb, process_id)]


def remove_tree(path):
    for attempt in range(10):
        try:
            shutil.rmtree(path) if path.is_dir() else path.unlink()
            return
        except FileNotFoundError:
            return
        except OSError:
            time.sleep(0.5)
    shutil.rmtree(path) if path.is_dir() else path.unlink()


def remove_work(context):
    work = context["work"]
    for path in list(work.iterdir()) if work.is_dir() else []:
        remove_tree(path)
    left = [path.name for path in work.iterdir()] if work.is_dir() else []
    if not left and context["made_work"]:
        work.rmdir()
    print(f"--work {work}: " + (f"STILL HOLDS {left}" if left else "every fixture, extracted file, fake adb and scratch data folder deleted" + (", the folder removed" if context["made_work"] else ", the folder left empty")))
    return [f"--work still holds {left}"] if left else []


# ===== 3. RUN: what executes when this file is used =====
# (none: imported by launcher/Tests/Smoke/android_import_smoke.py)
