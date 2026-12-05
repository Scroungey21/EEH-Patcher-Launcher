"""Install the staged build (from verify_build.py) into the live game, reversibly.

    python deploy.py            # back up live DLLs, then copy staging -> epic_Data/Managed
    python deploy.py --rollback <backups/live_YYYYmmdd_HHMMSS>

Never touches Assembly-CSharp.dll.orig.
"""
import argparse
import hashlib
import shutil
import time
from pathlib import Path

from eeh import paths

FILES = {"Assembly-CSharp.dll": paths.STAGING / "Assembly-CSharp.dll",
         "EEHOffline.dll": paths.STAGING / "helper-bin" / "EEHOffline.dll"}


def sha(p):
    return hashlib.sha256(p.read_bytes()).hexdigest()[:16]


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--rollback")
    a = ap.parse_args()
    if a.rollback:
        src = Path(a.rollback)
        for name in FILES:
            shutil.copy2(src / name, paths.MANAGED / name)
            print("restored", name, sha(paths.MANAGED / name))
        return
    backup = paths.BACKUPS / f"live_{time.strftime('%Y%m%d_%H%M%S')}"
    backup.mkdir(parents=True)
    for name, staged in FILES.items():
        live = paths.MANAGED / name
        shutil.copy2(live, backup / name)
        if sha(live) == sha(staged):
            print(f"{name}: unchanged ({sha(live)})")
            continue
        shutil.copy2(staged, live)
        print(f"{name}: {sha(backup / name)} -> {sha(live)}")
    print("backup:", backup)


if __name__ == "__main__":
    main()
