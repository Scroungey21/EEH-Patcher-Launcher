# Elements: Epic Heroes offline restoration

A patch and a Windows launcher that make *Elements: Epic Heroes* playable again now that its servers are gone. You need your own Steam copy of the game.

<p align="center">
  <img src="docs/media/launcher-tour.gif" width="820" alt="The launcher stepping through its screens: Home with the Play button, Game files, Saves with two profiles, Mods with two demo mods, Gameplay and graphics, Logs and Settings">
</p>

> [!NOTE]
> Work in progress, version 0.0.3a. The launcher installs and checks the patch, plays the game, keeps your saves safe, manages mods and updates itself. Extraction tools, a health screen and patching the Android build are not built yet (see [Status](#status)). No release is published yet, so the download link below is empty until one is.

*Elements: Epic Heroes* is a Unity 4.6.3 action RPG (Windows, 32-bit Direct3D 9). Its login, save sync, shop and level-finish calls went to Steam and to Photon servers that no longer exist, so the game hangs on "Connecting" and cannot be played. This project replaces those calls with a small server that runs inside the game, and wraps the whole thing in a launcher.

<p align="center">
  <img src="docs/media/game-town.jpg" width="400" alt="The village hub of the patched game running at level 14, with the hero party, a portal and shopkeepers">
  <img src="docs/media/game-forest.jpg" width="400" alt="A forest mission in the patched game with the three-hero party and potions on screen">
</p>

## What is in it

- **The offline patch.** 82 changes to the game's `Assembly-CSharp.dll`, made with Mono.Cecil. They skip the Steam login, use a guest account and stop every network sync. The launcher builds the patch from the sources in this repository, so you can read what it changes.
- **A local server inside the game.** `EEHOffline.dll` answers the game's own server requests from local state, saves through the game's own save path, and blocks every outgoing web request.
- **The launcher.** An Avalonia desktop app that finds the game, checks and repairs the patch, backs up your save, switches gameplay options, manages mods and updates itself.
- **A console twin.** `eeh-core` runs every launcher action from a terminal and prints JSON, for scripts and for bug reports.

The launcher screens below come from the self-contained release build. Most were captured on a scratch copy of the game and a scratch data folder, so the mods are two demo mods and the update is a test release served from the same computer. Three shots ran on the author's development copy, read-only: the two Game files ones that name an install path, and the ReShade row that shows a ReShade installed by the user.

## Play, with a safety net

<p align="center">
  <img src="docs/media/launcher-home.jpg" width="800" alt="Launcher Home screen: the game's key art, a Play button, and a line saying the offline patch is applied and verified, with the offline patch state, the profile Main and the mode Custom below it">
</p>

Home shows the patch state, the profile and the mode. Every Play first takes a checked backup of your save. If the game crashes or is killed, the launcher offers to put back the save from before the session at its next start. While the game runs, Home shows a session card with Force quit, and a summary when you are back.

## Check, verify and repair the game files

**Verify** rebuilds the patch from the untouched original DLL and compares it with the file in your game folder. Nothing is written to the game while it runs:

<p align="center">
  <img src="docs/media/verify-patch.gif" width="820" alt="The Offline patch section of Game files: pressing Verify greys out the buttons while a line counts the seconds of 'Rebuilding the patch from the original DLL', then it reads 'Verified: identical to a fresh patch'">
</p>

**Check files** hashes every file in the game folder and lists what differs from a baseline. The baseline only exists on the author's development copy. On a plain Steam install it answers that there is no baseline, and Verify is the check to use. Repair, Remove patch and Roll back put files back, and every one of them keeps a backup of what it replaced.

<p align="center">
  <img src="docs/media/check-files.gif" width="820" alt="Game files screen on the development copy: pressing Check files shows a progress bar hashing 156 files, then a note that only files owned by the patch differ">
</p>

<p align="center">
  <img src="docs/media/launcher-game-files.png" width="800" alt="Game files screen: install path, Unity 4.6.3f1, 82 patches of which 81 change the game, the applied patch hashes and a Roll back list holding a backup made before a repair">
</p>

## Saves and profiles

<p align="center">
  <img src="docs/media/launcher-saves.png" width="800" alt="Saves screen: two profiles, Main (active) and Faithful, a deleted profile that can be restored, Back up now and Reset save buttons, and a list of 13 backups">
</p>

A profile is a save, a set of mods and a set of gameplay options. Make, rename, duplicate and switch profiles, delete one and restore it later, back up the save by hand, or start over. The launcher backs up before every launch, reset, restore and profile switch, and a save integrity check is there when you want one.

## Faithful or your own changes

Every gameplay or comfort change is a switch, and each one names the patch it uses. **Faithful restoration** turns the gameplay changes off, so you get the game as it shipped, made to work offline. **Custom** lets you pick.

<p align="center">
  <img src="docs/media/faithful-vs-custom.gif" width="820" alt="Gameplay and graphics screen: the Custom tab with the gameplay switches on, then the Faithful restoration tab selected and the switches turning off">
</p>

<p align="center">
  <img src="docs/media/launcher-gameplay.png" width="800" alt="Gameplay and graphics screen in Custom mode: switches for 60 percent companion experience, all heroes available, triple experience on replayed missions and more">
</p>

## ReShade is optional

ReShade changes how the game looks. It is a separate program by crosire, not part of this project, and the launcher does nothing with it unless you ask.

<p align="center">
  <img src="docs/media/launcher-reshade-off.png" width="390" alt="Graphics group on a game folder with no ReShade: an 'Install ReShade (optional)' row with an Install button, and the line that nothing is downloaded until you press it">
  <img src="docs/media/launcher-reshade-yours.png" width="390" alt="Graphics group on a game folder that already has ReShade: 'ReShade 6.7.3, installed by you' with a Let the launcher manage ReShade button">
</p>

- With no ReShade in the game folder, the row reads *Install ReShade (optional)*. A sheet names both sources before anything is downloaded: the official setup from reshade.me and the standard shaders from GitHub (crosire/reshade-shaders). The launcher then writes `d3d9.dll`, a minimal `ReShade.ini` (only if you have none) and `reshade-shaders\`, and records the SHA-256 of every file it wrote.
- Once a day at start, the launcher looks for a newer ReShade, but only for one it installed. It shows the new version with an Update button and never downloads it on its own. The check has its own switch in Settings.
- A ReShade you installed yourself shows as "installed by you" and is left alone. *Let the launcher manage ReShade* backs up your files first, and Remove puts your DLL back.
- Remove takes out only the files the launcher wrote that you have not changed.

The install, update and remove paths are tested against a local test server only. No ReShade was downloaded from the internet while building this page. This project is not affiliated with ReShade.

## Mods, and which one wins

Install mods from ZIP files or from community repositories, switch them on and off, and set their order. When two mods replace the same file, the later one in the list wins, and the earlier one shows an *Overrides* badge. The launcher backs up every game file a mod replaces and puts it back when you take the mod out.

<p align="center">
  <img src="docs/media/launcher-mods.png" width="800" alt="Mods screen with two demo texture mods, Demo tint (red) at position 1 and Demo tint (blue) at position 2, the second marked 'Overrides Demo tint (red)', and an Apply now button">
</p>

<p align="center">
  <img src="docs/media/mods-reorder.gif" width="820" alt="Mods screen: Demo tint (red) is moved below Demo tint (blue) with the keyboard, and the Overrides badge moves from the blue mod to the red one">
</p>

The two demo mods tint the village textures of one game file, one red and one blue. Same two mods, same game, only the order differs. Screenshots from the in-game test runs:

<p align="center">
  <img src="docs/media/game-mods-baseline.jpg" width="262" alt="The village hub with no mods: red roofs, grey cobblestones and green grass">
  <img src="docs/media/game-mods-blue.jpg" width="262" alt="The same village with the order red then blue: the cobblestones and roofs are tinted blue">
  <img src="docs/media/game-mods-red.jpg" width="262" alt="The same village with the order blue then red: the cobblestones and roofs are tinted red">
</p>

<p align="center">
  <img src="docs/media/mods-later-wins.gif" width="640" alt="Three frames, each with the launcher's mod list above the game: no mods and the normal village, red then blue and a blue village, blue then red and a red village">
</p>

The launcher's mod list was captured separately on a scratch copy, in the same two orders.

## Logs

<p align="center">
  <img src="docs/media/launcher-logs.png" width="800" alt="Logs screen on the Game tab showing the Unity startup log, with Game, Launcher and Patcher tabs, a filter box, Copy and Open folder buttons">
</p>

The game's log, the launcher's own log and the patcher's report, each with a filter and a Copy button.

## The launcher updates itself

The launcher reads its updates from this repository's GitHub Releases.

<p align="center">
  <img src="docs/media/launcher-update.gif" width="820" alt="Settings screen: pressing Check now changes 'Launcher 0.0.3a, not checked yet' to 'Launcher 0.0.4 is available' with Download and restart and Check now buttons. The release is a test release served from this computer">
</p>

That 0.0.4 does not exist. The shot ran against a test release served from the same computer, and the launcher switches in that capture were off. By default:

- **Check for launcher updates** (on) asks GitHub once a day at start whether a newer release exists.
- **Install launcher updates automatically** (on) also downloads it, checks it against the release's `SHA256SUMS.txt`, and installs it when you close the launcher. Turn it off to be told only, and press *Download and restart* yourself.
- An update replaces only the launcher's own files, one at a time, with the two programs last. If one is interrupted, the launcher puts the old files back at its next start. *Go back* returns to the previous version once.
- Nothing is updated while the game runs. A launcher built from source is never replaced. It links to the release page instead.

The launcher contacts the network only for these checks, for mod repositories you open, and for a ReShade you asked for. The game itself never does.

## Install

You need Windows 10 or 11 (64-bit) and the Steam copy of the game (app 410490).

1. Download `EEH-Launcher-v<version>-win-x64.zip` and `SHA256SUMS.txt` from this repository's [Releases](../../releases) page, once a release is published there.
2. Check the ZIP's SHA-256 against `SHA256SUMS.txt`, for example with `Get-FileHash EEH-Launcher-v0.0.3a-win-x64.zip`.
3. Unpack the ZIP into a folder you can write to, for example `%LOCALAPPDATA%\Programs\EEH Launcher`. Do not unpack it into the game folder.
4. Start `EEH.Launcher.exe`. The release is self-contained, so you do not need to install .NET or Python. The launcher finds the game through Steam and remembers the folder. To pick another folder, use Change on the Game files screen.
5. Game files shows the patch state. Verify checks it against the original, and Repair puts it right.

Do not start the launcher with "Run as administrator". It does not need administrator rights, and it refuses to update itself while it has them. The release ZIP was built and run on the author's machine only.

## Build from source

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download) and the game installed. The in-game helper compiles against the game's own `UnityEngine.dll`, so tell the build where the game is:

```powershell
git clone https://github.com/Scroungey21/EEH-Patcher-Launcher.git
cd EEH-Patcher-Launcher
$env:EEH_GAME_FOLDER = '<your game folder, the one that holds epic.exe>'
dotnet build "launcher/Launcher.Release.slnx" -c Release
dotnet run --project "launcher/App/EEH.Launcher.csproj" -c Release --no-build
```

`Launcher.Release.slnx` builds the three shipped projects: Core, the console `eeh-core` and the app. The development solution `launcher/Launcher.slnx` also lists the tests, which stay in the author's working copy, so it does not load in a clone. A Release build of an export of the tracked files finished with 0 errors and 21 warnings in 18 seconds on the author's machine, with the NuGet packages already restored. The first build downloads them.

The console twin:

```powershell
dotnet run --project "launcher/Cli/EEH.Cli.csproj" -c Release --no-build -- patch-state
dotnet run --project "launcher/Cli/EEH.Cli.csproj" -c Release --no-build -- check-files
```

Each command prints one JSON line per progress step and a final `result` line.

## What it changes on your disk and how to undo it

- The patch replaces `epic_Data/Managed/Assembly-CSharp.dll` and adds `EEHOffline.dll`. The untouched original is kept as `Assembly-CSharp.dll.orig`, which the patcher refuses to overwrite. *Remove patch* and *Roll back* on Game files put the original back.
- Your save lives in the registry (`HKCU\Software\Zadzen Games\Elements: Epic Heroes`) and in `eeh_local.db` under `LocalLow`. The launcher backs both up before every Play.
- The launcher's own data (settings, profiles, backups, mods, logs) is in `%LOCALAPPDATA%\EEHRestoration\`.
- Mods back up every game file they replace. ReShade is written only when you ask for it.
- Steam's *Verify integrity of game files* restores the original game.

## Status

- **Tested in the game:** a clean first boot and a boot with an existing save, the first mission (village, map, Forest 1, victory, back home), save and load across a normal restart, a hard kill and a reset, and the two demo mods (the village screenshots above).
- **Not tested yet:** most quests and dungeons, the merchant and economy, and crystals, teeth and hero experience in saves.
- **Launcher phases done:** inspection, the patch lifecycle, saves and profiles, the play loop, the gameplay switches with Faithful mode, mods, the Android import, and self-update with the optional ReShade.
- **Next:** extraction tools and SDK status, then a health screen with an accessibility pass, then patching the Android build. The Tools screen shows the Android platform tools only, and the Health screen is a placeholder.
- The automated tests and the in-game test harness live outside this repository.

## Where things are

| Folder | What is in it |
|---|---|
| `launcher/` | The launcher: `App` (the Avalonia window), `Core` (every action, rule and connection) and `Cli` (`eeh-core`), with the specification ([BUILD_PROMPT.md](launcher/BUILD_PROMPT.md)), the file map ([ARCHITECTURE.md](launcher/ARCHITECTURE.md)) and the reasons behind each choice ([DECISIONS.md](launcher/DECISIONS.md)) |
| `patcher/IlPatcher/` | The Mono.Cecil tool that applies the 82 patches to the original assembly |
| `OfflineHelper/` | `EEHOffline.dll`: the local server, the network guard, the save manager and the runtime switches |
| `docs/media/` | The screenshots and GIFs on this page |

## Legal

This is an unofficial, non-commercial fan project. It is not made by, affiliated with or endorsed by the game's developer or publisher. *Elements: Epic Heroes* and related names belong to their owners. The repository contains no game files, art or fonts. The screenshots show the launcher and the game running on the author's own copy, so they contain the game's art. You need your own legitimate copy of the game.

License: not chosen yet.
