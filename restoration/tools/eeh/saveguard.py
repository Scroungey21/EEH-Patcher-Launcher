"""Protect the user's real save around every automated run.

    with SaveGuard(run_dir, profile="clean"):   # or "current", or a fixture folder
        ... launch the game ...

On enter: export the registry save + copy persistentDataPath into run_dir/save_before,
then install the requested test profile. On exit (always, even on crash/Ctrl-C):
put the user's save back exactly as it was. The baseline backup in restoration/backups
is a second safety net and is never touched by this code.
"""
import shutil
import subprocess
from pathlib import Path

from . import paths


def _reg(*args):
    return subprocess.run(["reg", *args], capture_output=True, text=True)


def key_exists():
    return _reg("query", paths.REG_KEY).returncode == 0


def export_save(dest: Path):
    dest.mkdir(parents=True, exist_ok=True)
    had_key = key_exists()
    if had_key:
        r = _reg("export", paths.REG_KEY, str(dest / "save_registry.reg"), "/y")
        if r.returncode != 0:
            raise RuntimeError("registry export failed: " + r.stderr)
    if paths.PERSISTENT.exists():
        shutil.copytree(paths.PERSISTENT, dest / "persistent", dirs_exist_ok=True,
                        ignore=shutil.ignore_patterns("Logs"))
    (dest / "had_key.txt").write_text("1" if had_key else "0")


def import_save(src: Path):
    """Replace the live save with the one in src (made by export_save)."""
    if key_exists():
        _reg("delete", paths.REG_KEY, "/f")
    reg_file = src / "save_registry.reg"
    if reg_file.exists():
        r = _reg("import", str(reg_file))
        if r.returncode != 0:
            raise RuntimeError("registry import failed: " + r.stderr)
    db = paths.PERSISTENT / "eeh_local.db"
    saved_db = src / "persistent" / "eeh_local.db"
    if saved_db.exists():
        paths.PERSISTENT.mkdir(parents=True, exist_ok=True)
        shutil.copy2(saved_db, db)
    elif db.exists():
        db.unlink()


def reset_save(backup: Path):
    """Reset offline data to a first-launch state. Never destructive: the current save is
    exported to `backup` first (import_save(backup) undoes the reset). Refuses to run while
    the game is running."""
    import psutil
    if any((p.info["name"] or "").lower() == "epic.exe" for p in psutil.process_iter(["name"])):
        raise RuntimeError("epic.exe is running - close the game before resetting its save")
    export_save(backup)
    import_save(Path("__no_such_dir__"))          # no registry key, no eeh_local.db


SENTINEL = paths.RUNS / ".guard_active"   # holds the save_before path while a guard is open


def recover():
    """If a previous harness was hard-killed mid-run (finally never ran), the sentinel is
    still there: kill the test game it left behind and put the user's save back."""
    if not SENTINEL.exists():
        return False
    import psutil
    before = Path(SENTINEL.read_text().strip())
    for p in psutil.process_iter(["name"]):
        if (p.info["name"] or "").lower() == "epic.exe":
            p.kill()
            p.wait(15)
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
            export_save(self.after)                       # evidence: what the run left behind
        finally:
            import_save(self.before)
            SENTINEL.unlink(missing_ok=True)
        return False
