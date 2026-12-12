"""Where everything lives. One place, so no tool hardcodes an install path.

Overrides (environment, read once at import; a self-test sets them before importing any eeh module):
    EEH_GAME_DIR      the game folder (default: the folder holding restoration/)
    EEH_STAGING_DIR   the staged build and patch report (default restoration/staging)
    EEH_RUNS_DIR      run evidence folders and the .guard_active / .flags_before sentinels (default restoration/runs)
    EEH_DOCS_DIR      generated docs (default restoration/docs)
The test ledger has its own override, EEH_LEDGER (eeh/ledger.py). The save location is never overridden
here: SaveGuard always protects the real save, and game.py starts only the game in GAME.
"""
import os
from pathlib import Path

RESTORATION = Path(__file__).resolve().parents[2]          # <game>/restoration
GAME = Path(os.environ.get("EEH_GAME_DIR", RESTORATION.parent))
EXE = GAME / "epic.exe"
FLAGS = GAME / "eeh_flags.json"                             # Phase 5 runtime switches (launcher-owned, BUILD_PROMPT 7.7)
DATA = GAME / "epic_Data"
MANAGED = DATA / "Managed"
ORIG_DLL = MANAGED / "Assembly-CSharp.dll.orig"
LIVE_DLL = MANAGED / "Assembly-CSharp.dll"
LIVE_HELPER = MANAGED / "EEHOffline.dll"
OUTPUT_LOG = DATA / "output_log.txt"
DECOMPILED = GAME / "decompiled" / "AssemblyCSharp" / "Assembly-CSharp.decompiled.cs"

# Unity 4.6 PlayerPrefs on Windows: registry. persistentDataPath: LocalLow (':' becomes '_').
REG_KEY = r"HKCU\Software\Zadzen Games\Elements: Epic Heroes"
PERSISTENT = Path(os.environ["USERPROFILE"]) / "AppData" / "LocalLow" / "Zadzen Games" / "Elements_ Epic Heroes"

STAGING = Path(os.environ.get("EEH_STAGING_DIR", RESTORATION / "staging"))
RUNS = Path(os.environ.get("EEH_RUNS_DIR", RESTORATION / "runs"))
BACKUPS = RESTORATION / "backups"
DATA_DIR = RESTORATION / "data"
DOCS = Path(os.environ.get("EEH_DOCS_DIR", RESTORATION / "docs"))
FIXTURES = RESTORATION / "fixtures"
