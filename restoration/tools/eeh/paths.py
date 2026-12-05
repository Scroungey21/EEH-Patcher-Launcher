"""Where everything lives. One place, so no tool hardcodes an install path."""
import os
from pathlib import Path

RESTORATION = Path(__file__).resolve().parents[2]          # <game>/restoration
GAME = Path(os.environ.get("EEH_GAME_DIR", RESTORATION.parent))
EXE = GAME / "epic.exe"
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

STAGING = RESTORATION / "staging"
RUNS = RESTORATION / "runs"
BACKUPS = RESTORATION / "backups"
DATA_DIR = RESTORATION / "data"
DOCS = RESTORATION / "docs"
FIXTURES = RESTORATION / "fixtures"
