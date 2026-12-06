"""Install the staged build (from verify_build.py) into the live game, reversibly, through eeh-core.

    python deploy.py                              # eeh-core repair: back up the live DLLs, patch the .orig
                                                  # with the staged patcher, install it and the staged helper
    python deploy.py --rollback <backup id>       # eeh-core rollback to that backup (an id from eeh-core list-backups,
                                                  # or that backup's folder: a path is checked against the list)

The backups now live in the launcher's data folder (%LOCALAPPDATA%\\EEHRestoration\\backups\\game\\<id>\\,
or EEH_DATA_FOLDER), the same list the launcher's Game files screen shows. The old
restoration/backups/live_YYYYmmdd_HHMMSS folders are still listed there and can still be passed to
--rollback (eeh-core reads them, never writes them). Nothing is written, and no backup is taken,
when the live DLLs already equal the fresh patch and the staged helper. A rollback backs up the files
it replaces first, so it can itself be rolled back. Never touches Assembly-CSharp.dll.orig.
"""
import argparse
import os
import sys
from pathlib import Path

from eeh import core, paths

PATCHER = paths.STAGING / "patcher-bin" / "IlPatcher.exe"
HELPER = paths.STAGING / "helper-bin" / "EEHOffline.dll"


def sha(value):
    return value[:16].lower() if value else "absent"


def same_folder(first, second):
    return os.path.normcase(os.path.realpath(first)) == os.path.normcase(os.path.realpath(second))


def backup_id(given):
    """--rollback's value as a backup id. A bare id passes as it is (eeh-core refuses an unknown one). A path is taken only
    when it is an existing folder that list-backups shows for this install, links resolved; its id is then used. Anything
    else is refused here, so a path is never quietly cut down to its last name."""
    if not any(mark in given for mark in "\\/:"):
        return given
    listed = core.run("list-backups", {"path": str(paths.GAME)}, check=True)["data"].get("backups", [])
    found = [entry["id"] for entry in listed if Path(given).is_dir() and same_folder(entry["folder"], given)]
    if not found:
        raise core.CoreError("BACKUP_NOT_FOUND", f"{given} is not the folder of a backup of this install; "
                                                 "pass an id from eeh-core list-backups (such as 20261206_140301 or live_20261205_193835)")
    return found[0]


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--rollback")
    a = ap.parse_args()
    try:
        if a.rollback:
            op = core.run("rollback", {"path": str(paths.GAME), "backup": backup_id(a.rollback)}, check=True)["data"]["operation"]
            for f in op["files"]:
                print("restored", f["name"], sha(f["afterSha256"]))
        else:
            op = core.run("repair", {"path": str(paths.GAME), "patcher": str(PATCHER), "helper": str(HELPER)},
                          check=True)["data"]["operation"]
            for f in op["files"]:
                if f["beforeSha256"] == f["afterSha256"]:
                    print(f"{f['name']}: unchanged ({sha(f['afterSha256'])})")
                else:
                    print(f"{f['name']}: {sha(f['beforeSha256'])} -> {sha(f['afterSha256'])}")
    except (core.CoreError, core.CoreMissing) as problem:
        print(problem, file=sys.stderr)
        return 1
    print("backup:", op["backup"]["folder"] if op["backup"] else "none (nothing changed)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
