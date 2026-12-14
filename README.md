# Elements: Epic Heroes — playable offline

If you remember heading out from the village with a party of heroes, this project is about making that possible again. *Elements: Epic Heroes* is a party-based action RPG, and the Windows Steam version depended on servers that are now gone. The offline patch gets your own copy past the old connection screen and back into the game.

<p align="center">
  <img src="docs/media/game-town.jpg" width="412" alt="The village hub with three heroes, shopkeepers and the portal">
  <img src="docs/media/game-forest.jpg" width="412" alt="A party of three heroes in a forest mission">
</p>

## Back to the village

Start a local campaign, put a party together, pick a mission from the map, and return to town with your progress saved on your PC. The patch handles the old sign-in, progress, and mission results on the same computer.

For a run closer to the original progression, use the launcher's **Faithful** profile. The restoration gives three heroes their own offline unlocks. Clear Desert to earn the Monk, Swamp for the Duelist, and Winter for the Engineer. In **Custom**, you can choose options such as skipping the tutorial or unlocking all heroes from the start.

The screenshots are from the patched Windows game. Testing has covered starting fresh, loading an existing save, the Forest 1 mission flow with a scripted victory, and save recovery after a restart or crash. Quests, dungeons, economy, and later-game progression still need a wider playthrough.

## Try it

You need Windows 10 or 11 (64-bit) and your own Steam installation of *Elements: Epic Heroes* (app 410490).

The [Releases page](../../releases) is where packaged downloads will go. The first GitHub Release is still pending. You can [build from source](#build-from-source) today.

1. Open `EEH.Launcher.exe` and let it find your Steam copy, or choose the folder containing `epic.exe`.
2. In **Game files**, check the patch status. Use **Repair** to apply the offline patch, or **Verify** to check a patch that's already installed.
3. Pick a profile and press **Play**. The launcher backs up your save before starting the game. **Remove patch** in Game files restores the original game assembly.

## Saves, mods, and the launcher

The launcher keeps separate saves and settings for different runs, with backups you can restore. It also handles patch verification and rollback, ZIP mods and load order, optional ReShade, and its own updates.

The village below shows two example texture mods. When both replace the same file, the one lower in the load order is the one you see in the game.

<p align="center">
  <img src="docs/media/game-mods-baseline.jpg" width="270" alt="Village with the original textures">
  <img src="docs/media/game-mods-blue.jpg" width="270" alt="Village with the blue texture mod applied last">
  <img src="docs/media/game-mods-red.jpg" width="270" alt="Village with the red texture mod applied last">
</p>

The **0.0.4 development build**, verified locally, adds built-in extraction of textures, audio, models, text, and fonts from your copy of the game, plus a texture viewer and SDK checks. This repository's source is currently at **0.0.3a**. Android import is available, and Android patching is planned.

## Build from source

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download) and point the build at your Steam copy. The offline helper builds against the game's `UnityEngine.dll`.

```powershell
git clone https://github.com/Scroungey21/EEH-Patcher-Launcher.git
cd EEH-Patcher-Launcher
$env:EEH_GAME_FOLDER = '<your game folder, the one that holds epic.exe>'
dotnet build "launcher/Launcher.Release.slnx" -c Release
dotnet run --project "launcher/App/EEH.Launcher.csproj" -c Release --no-build
```

For scripts, `eeh-core` exposes the same actions as JSON lines. Start with `patch-state`. The [launcher docs](launcher/README.md) cover the project layout. The [launcher architecture](launcher/ARCHITECTURE.md) and [specification](launcher/BUILD_PROMPT.md) go into more detail. The [patcher](patcher/IlPatcher/) modifies the game assembly, and the [offline helper](OfflineHelper/) supplies the game's local services.

<details>
<summary>What the patch changes on disk</summary>

- The patch replaces `epic_Data/Managed/Assembly-CSharp.dll` and adds `EEHOffline.dll`. It keeps the original assembly as `Assembly-CSharp.dll.orig`.
- The game saves to the Windows registry and to `eeh_local.db` under `LocalLow`. The launcher backs up both before Play and keeps its profiles, settings, mods, and logs under `%LOCALAPPDATA%\EEHRestoration\`.

</details>

This is an unofficial, non-commercial fan restoration. The screenshots show the original game. Bring your own legitimate copy to play.
