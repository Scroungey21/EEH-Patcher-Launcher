"""Protect the user's real save around every automated run.

    with SaveGuard(run_dir, profile="clean"):   # or "current", or a fixture folder
        ... launch the game ...

On enter: export the registry save + copy persistentDataPath into run_dir/save_before,
then install the requested test profile. On exit (always, even on crash/Ctrl-C):
put the user's save back exactly as it was. The baseline backup in restoration/backups
is a second safety net and is never touched by this code.

Since the Phase 3 handover (launcher/BUILD_PROMPT.md 8) eeh-core owns the save: every export,
restore and reset here is one eeh/core.py run() call (save-state, save-backup {"folder"},
save-restore {"folder"}, save-reset), in the same SaveGuard layout as before: save_registry.reg
(only when the key exists), persistent/ (the LocalLow folder without Logs), had_key.txt. Each call
gets the save location of eeh/paths.py (EEH_SAVE_KEY = paths.REG_KEY, EEH_SAVE_FOLDER =
paths.PERSISTENT) and its own data folder (EEH_DATA_FOLDER when set, else HARNESS_DATA), where the
core keeps a checked backup of the live save before each restore and reset. eeh-core refuses a
save write while any epic.exe runs (GAME_RUNNING); import_save and the exit export wait up to
GAME_WAIT seconds for the test game a run has just stopped.
Harness-only, and so still Python: the .guard_active sentinel and recover(), which kills the test
game a hard-killed run left behind, removes <game>/eeh_test and puts a set-aside ReShade d3d9.dll
back (the launcher never closes a process it did not start), and since Phase 5 puts back the
eeh_flags.json a run replaced (eeh/flags.py recover()).
"""
import os
import shutil
import time
from pathlib import Path

from . import core, flags, paths

HARNESS_DATA = Path(os.environ.get("LOCALAPPDATA", Path.home() / "AppData" / "Local")) / "EEHRestoration-harness"
LAYOUT = ("save_registry.reg", "persistent", "had_key.txt")   # a folder holding none of these is no save
GAME_WAIT = 30      # seconds a save write waits for a closing test game (ReShade can delay quitting, ISS-015)
GAME_POLL = 2


def _environment():
    return {"EEH_DATA_FOLDER": os.environ.get("EEH_DATA_FOLDER") or str(HARNESS_DATA),
            "EEH_SAVE_KEY": paths.REG_KEY, "EEH_SAVE_FOLDER": str(paths.PERSISTENT)}


def _core(command, args, wait_for_game=False):
    """eeh-core's data for one save command; core.CoreError when it refuses (GAME_RUNNING retried while waiting)."""
    deadline = time.monotonic() + (GAME_WAIT if wait_for_game else 0)
    while True:
        try:
            return core.run(command, args, check=True, env=_environment())["data"]
        except core.CoreError as problem:
            if problem.code != "GAME_RUNNING" or time.monotonic() >= deadline:
                raise
        time.sleep(GAME_POLL)


def key_exists():
    return bool(_core("save-state", {})["live"]["hadKey"])


def export_save(dest: Path, wait_for_game=False):
    """The live save into dest (a new or empty folder), read back and checked by eeh-core."""
    _core("save-backup", {"folder": str(Path(dest).resolve())}, wait_for_game)


def import_save(src: Path):
    """Replace the live save with the one in src (made by export_save). A missing folder, or one holding
    no save file, gives a first launch (no registry key, no eeh_local.db), as it always did."""
    src = Path(src)
    if src.is_dir() and any((src / name).exists() for name in LAYOUT):
        _core("save-restore", {"folder": str(src.resolve())}, wait_for_game=True)
    else:
        _core("save-reset", {}, wait_for_game=True)


def reset_save(backup: Path):
    """Reset offline data to a first-launch state. Never destructive: the current save is
    exported to `backup` first (import_save(backup) undoes the reset). Refused (GAME_RUNNING)
    while the game is running."""
    _core("save-reset", {"folder": str(Path(backup).resolve())})


SENTINEL = paths.RUNS / ".guard_active"   # holds the save_before path while a guard is open


def recover():
    """If a previous harness was hard-killed mid-run (finally never ran), the sentinel is
    still there: kill the test game it left behind and put the user's save back.
    Phase 5: a runs/.flags_before.json left by eeh/flags.py is handled first, on its own (a run
    writes eeh_flags.json inside the guard, so both are normally left together)."""
    flags.recover()
    if not SENTINEL.exists():
        return False
    import psutil
    before = Path(SENTINEL.read_text().strip())
    for p in psutil.process_iter(["name"]):                       # harness-only: the test game left behind
        if (p.info["name"] or "").lower() == "epic.exe":
            p.kill()
            p.wait(15)
    _core("recover", {"choice": "keep"})    # a core write the killed run left open: save_before decides below
    import_save(before)
    shutil.rmtree(paths.GAME / "eeh_test", ignore_errors=True)   # never leave a scenario armed
    off = paths.GAME / "d3d9.dll.eeh-disabled"                    # ReShade set aside by a test run
    if off.exists() and not (paths.GAME / "d3d9.dll").exists():
        off.rename(paths.GAME / "d3d9.dll")
    SENTINEL.unlink()
    print(f"[saveguard] recovered user save from interrupted run: {before}")
    return True


class SaveGuard:
    def __init__(self, run_dir: Path, profile: str = "current"):
        self.before = run_dir / "save_before"
        self.after = run_dir / "save_after"
        self.profile = profile

    def __enter__(self):
        recover()
        import psutil
        if any((p.info["name"] or "").lower() == "epic.exe" for p in psutil.process_iter(["name"])):
            raise RuntimeError("epic.exe is running (the user may be playing) - not touching the save")
        export_save(self.before)
        SENTINEL.parent.mkdir(parents=True, exist_ok=True)
        SENTINEL.write_text(str(self.before))
        if self.profile == "clean":
            import_save(Path("__no_such_dir__"))          # empty profile = first launch (as reset_save)
        elif self.profile != "current":
            import_save(Path(self.profile))
        return self

    def __exit__(self, *exc):
        try:
            export_save(self.after, wait_for_game=True)   # evidence: what the run left behind
        finally:
            import_save(self.before)                      # waits for a closing game itself
            SENTINEL.unlink(missing_ok=True)
        return False
