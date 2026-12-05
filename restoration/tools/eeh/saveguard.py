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


class SaveGuard:
    def __init__(self, run_dir: Path, profile: str = "current"):
        self.before = run_dir / "save_before"
        self.after = run_dir / "save_after"
        self.profile = profile

    def __enter__(self):
        export_save(self.before)
        if self.profile == "clean":
            import_save(Path("__no_such_dir__"))          # empty profile = first launch
        elif self.profile != "current":
            import_save(Path(self.profile))
        return self

    def __exit__(self, *exc):
        try:
            export_save(self.after)                       # evidence: what the run left behind
        finally:
            import_save(self.before)
        return False
