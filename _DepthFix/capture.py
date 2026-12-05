#!/usr/bin/env python
"""Boot epic.exe, dismiss the Unity 'Configuration' dialog (Play!), wait for the
hub, trigger a ReShade screenshot via a posted key message (focus-independent),
then kill the game and stash the shot under a stable label.

Backs up ReShadePreset.ini + ReShade.ini to *.capbak, sets a single technique +
SkipLoadingDisabledEffects=1 (fast compile) + AutoSavePreset=0 + KeyScreenshot=F12
BEFORE launch (ReShade reads its ini only at start), and ALWAYS restores both in a
finally AFTER the kill (then asserts the preset's Techniques line is back verbatim).
Prints a JSON RESULT.

Usage: python capture.py <technique-or-empty> <label> [boot_wait_s]
"""
import os, sys, time, glob, subprocess, ctypes, json, shutil
from ctypes import wintypes

GAME = r"D:\Downloads\Elements Epic Heroes - Steam Copy"
EXE = os.path.join(GAME, "epic.exe")
LOG = os.path.join(GAME, "epic_Data", "output_log.txt")
RESHADE_LOG = os.path.join(GAME, "ReShade.log")
PRESET = os.path.join(GAME, "ReShadePreset.ini")
INI = os.path.join(GAME, "ReShade.ini")
SHOTDIR = os.path.join(GAME, "_DepthFix", "shots")
VK_F12 = 0x7B
WM_KEYDOWN, WM_KEYUP, BM_CLICK = 0x100, 0x101, 0x00F5
u = ctypes.windll.user32

def _read(p): return open(p, encoding="utf-8", errors="surrogateescape").read()
def _write(p, s): open(p, "w", encoding="utf-8", errors="surrogateescape").write(s)

def set_ini_key(path, section, key, value):
    lines = _read(path).split("\n")
    out, insec, done = [], False, False
    for l in lines:
        s = l.strip()
        if s.startswith("[") and s.endswith("]"):
            if insec and not done:
                out.append(f"{key}={value}"); done = True
            insec = (s[1:-1] == section)
        if insec and s.lower().startswith(key.lower() + "="):
            out.append(f"{key}={value}"); done = True; continue
        out.append(l)
    if not done:
        out.append(f"[{section}]"); out.append(f"{key}={value}")
    _write(path, "\n".join(out))

def set_techniques(tech):
    p = _read(PRESET).split("\n")
    p = [(f"Techniques={tech}" if x.lower().startswith("techniques=") else x) for x in p]
    if not any(x.lower().startswith("techniques=") for x in p):
        p.insert(0, f"Techniques={tech}")
    _write(PRESET, "\n".join(p))

def enum_top():
    res = []
    @ctypes.WINFUNCTYPE(ctypes.c_bool, wintypes.HWND, wintypes.LPARAM)
    def cb(h, l):
        if u.IsWindowVisible(h):
            n = u.GetWindowTextLengthW(h); b = ctypes.create_unicode_buffer(n + 1)
            u.GetWindowTextW(h, b, n + 1); res.append((h, b.value or ""))
        return True
    u.EnumWindows(cb, 0)
    return res

def find_child(parent, text):
    hit = []
    @ctypes.WINFUNCTYPE(ctypes.c_bool, wintypes.HWND, wintypes.LPARAM)
    def cb(h, l):
        n = u.GetWindowTextLengthW(h); b = ctypes.create_unicode_buffer(n + 1)
        u.GetWindowTextW(h, b, n + 1)
        if text.lower() in (b.value or "").lower(): hit.append(h)
        return True
    u.EnumChildWindows(parent, cb, 0)
    return hit[0] if hit else None

def wait_marker(path, marker, t0, timeout):
    end = time.time() + timeout
    while time.time() < end:
        try:
            if os.path.getmtime(path) >= t0 and marker in _read(path):
                return True
        except Exception:
            pass
        time.sleep(0.4)
    return False

def new_pngs(t0):
    found = []
    for d in (SHOTDIR, GAME):
        for p in glob.glob(os.path.join(d, "*.png")):
            try:
                if os.path.getmtime(p) >= t0:
                    found.append(p)
            except Exception:
                pass
    return found

def main():
    tech = sys.argv[1] if len(sys.argv) > 1 else ""
    label = sys.argv[2] if len(sys.argv) > 2 else "shot"
    boot_wait = int(sys.argv[3]) if len(sys.argv) > 3 else 12
    os.makedirs(SHOTDIR, exist_ok=True)
    pres_bak, ini_bak = PRESET + ".capbak", INI + ".capbak"
    # A leftover .capbak means a prior run died hard (taskkill/crash) with the config
    # still modified. Treat an existing .capbak as the true pristine source and recover
    # the live file from it, rather than snapshotting the modified config as "pristine".
    if os.path.exists(pres_bak): shutil.copy2(pres_bak, PRESET)
    else: shutil.copy2(PRESET, pres_bak)
    if os.path.exists(ini_bak): shutil.copy2(ini_bak, INI)
    else: shutil.copy2(INI, ini_bak)
    orig_pres = _read(PRESET)
    booted = False; dlg = ""; gh = 0; saved = None; restored_ok = False
    try:
        set_techniques(tech)
        set_ini_key(INI, "GENERAL", "SkipLoadingDisabledEffects", "1")
        set_ini_key(INI, "INPUT", "KeyScreenshot", "123,0,0,0")
        set_ini_key(INI, "GENERAL", "SavePath", ".\\_DepthFix\\shots\\")
        set_ini_key(INI, "SCREENSHOT", "SavePath", ".\\_DepthFix\\shots\\")
        set_ini_key(INI, "OVERLAY", "AutoSavePreset", "0")
        try: os.remove(LOG)
        except Exception: pass
        try: open(RESHADE_LOG, "w").close()
        except Exception: pass

        t0 = time.time()
        proc = subprocess.Popen([EXE], cwd=GAME)
        end = time.time() + 40
        while time.time() < end and not dlg:
            for h, t in enum_top():
                if "configuration" in t.lower():
                    btn = find_child(h, "Play")
                    if btn:
                        u.SetForegroundWindow(h); time.sleep(0.2)
                        u.SendMessageW(btn, BM_CLICK, 0, 0); dlg = "btn:Play!"; break
            time.sleep(0.3)
        booted = wait_marker(LOG, "HomeGameManager", t0, boot_wait + 60)
        for h, t in enum_top():
            if t.strip() == "Elements: Epic Heroes":
                gh = h; break
        if not gh:
            for h, t in enum_top():
                if "epic heroes" in t.lower() and "config" not in t.lower():
                    gh = h; break
        time.sleep(4.0)  # let the single technique compile
        deadline = time.time() + 30
        while time.time() < deadline and not saved:
            if gh:
                u.PostMessageW(gh, WM_KEYDOWN, VK_F12, 0)
                u.PostMessageW(gh, WM_KEYUP, VK_F12, 0)
            time.sleep(2.0)
            pngs = new_pngs(t0)
            if pngs:
                newest = max(pngs, key=os.path.getmtime)
                dst = os.path.join(SHOTDIR, label + ".png")
                try:
                    if os.path.abspath(newest) != os.path.abspath(dst):
                        if os.path.exists(dst): os.remove(dst)
                        os.rename(newest, dst)
                    saved = dst
                except Exception:
                    saved = newest
        try: shutil.copy2(RESHADE_LOG, os.path.join(SHOTDIR, label + ".reshade.log"))
        except Exception: pass
        subprocess.run(["taskkill", "/F", "/T", "/IM", "epic.exe"], capture_output=True)
        time.sleep(1.0)
    finally:
        shutil.copy2(pres_bak, PRESET); shutil.copy2(ini_bak, INI)
        try: os.remove(pres_bak); os.remove(ini_bak)
        except Exception: pass
        restored_ok = (_read(PRESET) == orig_pres)
    print("RESULT " + json.dumps({"label": label, "booted": booted, "dlg": dlg,
          "game_win": bool(gh), "png": saved, "preset_restored": restored_ok}))

if __name__ == "__main__":
    main()
