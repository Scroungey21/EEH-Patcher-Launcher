# Elements: Epic Heroes — Restoration workspace

This folder is the control center for the restoration. It holds the test harness, the master inventory, the benchmark, the issue tracker and the generated documentation. The game install is one level up and is only modified through the patcher and launcher, never by hand.

## Quick start (Windows, Python 3.11+ with `UnityPy psutil pillow`, .NET SDK 10, `ilspycmd`)

```powershell
cd restoration\tools
python verify_build.py                 # rebuild patch from source, prove it matches the live install
python smoke.py --profile current      # boot test with a COPY of your save (your save is restored after)
python smoke.py --profile clean        # first-launch boot test
python benchmark.py                    # regenerate inventory, benchmark, patch manifest, issues
```

## What lives where

| Path | What |
|---|---|
| `tools/eeh/paths.py` | Every location in one place. Set `EEH_GAME_DIR` to test another copy |
| `tools/eeh/saveguard.py` | Backs up the real save (registry + LocalLow), installs a test profile, and always restores the real save afterwards |
| `tools/eeh/game.py` | Launches `epic.exe` windowed, dismisses the Unity config dialog, takes screenshots, and always kills the process |
| `tools/eeh/logscan.py` | Turns Unity `output_log.txt` into structured evidence: exceptions, scene loads, local-server ops |
| `tools/eeh/ledger.py` | Append-only test results (`data/results.jsonl`). Status and scores are derived **only** from here |
| `tools/verify_build.py` | Regression: reproducible build, every patch applies, IL validation |
| `tools/smoke.py` | Boot tests (clean / returning profile) |
| `tools/scenario.py` | Gameplay scenarios run by the in-process `TestDriver` (`OfflineHelper/TestDriver.cs`). It is inert unless `eeh_test/scenario.txt` exists, and the harness always removes that file |
| `tools/saveload.py` | Save/load integrity: `restart` and `kill` boot a second game from the save the first run left behind and compare state; `reset` checks reset + restore round trip |
| `scenarios/*.txt` | Scenario scripts: header (`test`, `covers`, `profile`, `expect`) plus driver commands |
| `tools/deploy.py` | Copies the staged build into `epic_Data/Managed` after backing up the live DLLs (`--rollback <backup>` undoes it) |
| `fixtures/` | Named save profiles for reproducible tests, e.g. `returning_l14` (not in git) |
| `tools/inventory.py` | Master inventory, generated from game data and decompiled enums |
| `tools/benchmark.py` | Weighted category scores plus history |
| `tools/manifest.py` | Patch manifest and issue list (generated) |
| `data/status_notes.json` | Per-item notes: what a passing test did not exercise (`scope`) and `cap: partial` to hold an item below working until that gap is tested |
| `data/` | Inventory, results ledger, issue tracker, patch classifications, benchmark history |
| `docs/` | `ARCHITECTURE.md`, `ROADMAP.md`, plus the generated `INVENTORY.md`, `BENCHMARK.md`, `PATCH_MANIFEST.md`, `ISSUES.md` |
| `runs/` | One folder per test run: log, screenshots, result.json, and the save before/after (not in git) |
| `backups/` | Baseline snapshot: game-file hashes plus your original save (not in git) |
| `staging/` | Build outputs. The patcher writes here, never directly into the game |

## Rules the tools enforce

- The original `Assembly-CSharp.dll.orig` is read-only input. The patcher refuses to overwrite it.
- Every game launch runs inside `SaveGuard`, so your save is restored even if the test crashes.
- A feature only counts as working once an automated test has passed against it. Earlier claims in the old docs are treated as unverified.
