# Elements: Epic Heroes offline restoration

A patch, a test harness and a Windows launcher that make *Elements: Epic Heroes* playable again now that its servers are gone. You need your own Steam copy of the game.

<p align="center">
  <img src="docs/media/launcher-tour.gif" width="820" alt="The launcher opening on Home, then the Game files screen, the Logs screen with its Game, Launcher and Patcher tabs, and the Settings screen">
</p>

> [!NOTE]
> Work in progress. The patch boots the game and passes its first scenarios and save/load tests, but most of the game is untested (see [Status](#status)). The launcher is at Phase 1 of 4: it inspects your install and shows logs, but its Play button, patch repair and save tools are not built yet.

*Elements: Epic Heroes* is a Unity 4.6.3 action RPG (Windows, 32-bit Direct3D 9). Its login, save sync, shop and level-finish calls went to Steam and to Photon servers that no longer exist, so the game hangs on "Connecting" and cannot be played. This project replaces those calls with a small server that runs inside the game.

<p align="center">
  <img src="docs/media/game-town.jpg" width="400" alt="The village hub of the patched game running at level 14, with the hero party, a portal and shopkeepers">
  <img src="docs/media/game-forest.jpg" width="400" alt="A forest mission in the patched game with the three-hero party and potions on screen">
</p>

## What you get

- **The offline patch.** 82 changes to the game's `Assembly-CSharp.dll` made with Mono.Cecil. 81 change the game's code; one targets a method that does not exist and does nothing ([ISS-003](restoration/docs/ISSUES.md)). They skip Steam login, use a guest account, and stop every network sync.
- **A local server inside the game.** `EEHOffline.dll` answers the game's own server requests from local state and saves through the game's existing save path. It blocks any outgoing web request, so the game makes no network connections.
- **A test harness.** It boots the game with a copy of your save, runs scripted scenarios inside the game, reads the log and takes screenshots. Your real save is always restored afterwards, even if the game crashes.
- **A launcher.** A .NET 10 and Avalonia desktop app, plus a console twin, `eeh-core`, that runs the same actions.

## The launcher today

<p align="center">
  <img src="docs/media/launcher-home.png" width="800" alt="Launcher Home screen with the game's key art, the Play button, and a line saying the offline patch is applied and verified">
</p>

Built so far (Phase 1, read-only):

| Screen | What it does |
|---|---|
| Home | Shows the patch state at a glance. The Play button is drawn but not connected yet. |
| Game files | Finds the install, reports the Unity version, and hashes all 156 game files against the baseline taken when the restoration started. Shows which patch build is installed. |
| Logs | The game's log, the launcher's own log and the patcher's report, with filter and copy. |
| Settings | Dark, light or system appearance. |

Verify, Repair, Remove patch, Roll back, Saves, Mods and Play arrive in later phases. The plan is in [launcher/BUILD_PROMPT.md](launcher/BUILD_PROMPT.md).

**Check files** compares every file in the game folder with the baseline and lists what differs. It takes about ten seconds here:

<p align="center">
  <img src="docs/media/check-files.gif" width="800" alt="Game files screen: pressing Check files runs a progress bar over 156 files and ends with a note that only patch-owned files differ">
</p>

<p align="center">
  <img src="docs/media/launcher-game-files.png" width="390" alt="Game files screen after a check, showing the install path, Unity 4.6.3f1, 82 patches and the applied patch hashes">
  <img src="docs/media/launcher-logs.png" width="390" alt="Logs screen on the Game tab showing the Unity startup log">
</p>

The launcher never bundles the game's art or font. It reads them from `%LOCALAPPDATA%\EEHRestoration\art\` if you have extracted them, and falls back to a plain look without them.

## Try it

You need Windows, Steam's copy of the game, the [.NET 10 SDK](https://dotnet.microsoft.com/download) and Python 3.11 or newer.

**Build and run the launcher**

```powershell
dotnet build "launcher/Launcher.slnx"
dotnet run --project "launcher/App/EEH.Launcher.csproj"
```

The launcher finds the game through Steam's library files (app 410490) and remembers the folder in `%LOCALAPPDATA%\EEHRestoration\settings.json`. Use the Change button on the Game files screen to pick another folder.

**Use the console twin**

```powershell
dotnet run --project "launcher/Cli/EEH.Cli.csproj" -- patch-state
dotnet run --project "launcher/Cli/EEH.Cli.csproj" -- check-files
```

Each command prints one JSON line per progress step and a final `result` line.

**Rebuild and check the patch** (needs `pip install UnityPy psutil pillow` and `ilspycmd`)

```powershell
cd restoration/tools
python verify_build.py              # rebuild the patch from source and compare it byte for byte with the installed DLL
python smoke.py --profile clean     # first-launch boot test
python scenario.py mission_forest1_win   # one scripted scenario from restoration/scenarios, run inside the game
```

Every test run keeps its log, screenshots and a before/after copy of the save under `restoration/runs/`.

## What it changes on your disk and how to undo it

- Replaces `epic_Data/Managed/Assembly-CSharp.dll` and adds `EEHOffline.dll`. The untouched original is kept as `Assembly-CSharp.dll.orig`, which the patcher refuses to overwrite.
- `restoration/tools/deploy.py` backs up the live DLLs before copying a build in. `deploy.py --rollback <backup>` puts them back.
- Your save lives in the registry (`HKCU\Software\Zadzen Games\Elements: Epic Heroes`) and in `eeh_local.db` under `LocalLow`. The harness exports both before every run and restores them after.
- Steam's *Verify integrity of game files* restores the original game.

## Status

The benchmark in [restoration/docs/BENCHMARK.md](restoration/docs/BENCHMARK.md) scores only items with a passing automated test. Everything else counts as zero, so the score is a floor.

- **12.15 / 100** overall. 15 of 328 required items have a passing test. None is known to fail.
- Passing: clean and returning-save boot, the first mission (village, map, Forest 1, victory, back home), and save/load across a normal restart, a hard kill and a reset.
- Not tested yet: most quests, dungeons, the merchant and economy, and crystals, teeth and hero experience in saves.
- Open problems are in [restoration/docs/ISSUES.md](restoration/docs/ISSUES.md). The Android version is blocked until an APK is available.

## Where things are

| Folder | What is in it |
|---|---|
| `patcher/` | `IlPatcher`, the Cecil tool that applies the 82 patches to the original assembly |
| `OfflineHelper/` | `EEHOffline.dll` sources: the local server, network guard, save manager, test driver |
| `restoration/` | Test harness, results ledger, benchmark and the generated docs |
| `launcher/` | The launcher (`App`, `Core`, `Cli`, `Tests`) and its specification and design reasons |
| `_TextureUpscale/`, `_DepthFix/` | Optional visual experiments, not part of the patch |
| `ElementsEpicHeroes_OfflinePatch_Wiki.md` | How the patches were found, including the one call stack behind every "Connecting" hang |

## Legal

This is an unofficial, non-commercial fan project. It is not made by, affiliated with or endorsed by the game's developer or publisher. *Elements: Epic Heroes* and related names belong to their owners. The repository contains no game files, art or fonts, and the screenshots show the game running on the author's own copy. You need your own legitimate copy of the game.

License: not chosen yet.
