# Elements: Epic Heroes, playable offline

*Elements: Epic Heroes* is a party-based action RPG. The Windows Steam version used to stop at the connection screen after its servers went away. This patch brings back the offline campaign on your own copy, and the launcher handles setup.

**[Download the Windows launcher](../../releases/latest)** · [Build or edit the launcher](#build-from-source)

<p align="center">
  <img src="docs/media/game-town.jpg" width="405" alt="The village hub with the hero party, shopkeepers and the portal">
  <img src="docs/media/game-forest.jpg" width="405" alt="Three heroes fighting in a forest mission">
</p>

## Back to the village

Put a party together, pick a mission from the map, and come back to town with your progress saved on your PC. The patch handles the old sign-in, saves, and mission results locally.

Use the **Faithful** profile for a run closer to the original progression. Clear Desert to earn the Monk, Swamp for the Duelist, and Winter for the Engineer. In **Custom**, you can skip the tutorial or unlock all heroes from the start.

Testing has covered starting fresh, loading an existing save, the Forest 1 mission flow with a scripted victory, and saves across a restart and a forced quit. Quests, dungeons, and the later-game economy still need more playtesting.

## Play on Windows

You need **Windows 10 or 11 (64-bit)** and your own Steam installation of *Elements: Epic Heroes* (app 410490).

1. Download the launcher ZIP and `SHA256SUMS.txt` from [GitHub Releases](../../releases/latest). Compare the ZIP with the published checksum using PowerShell's `Get-FileHash`.
2. Extract the ZIP into a folder you can write to, separate from the game. Open `EEH.Launcher.exe` and let it find your Steam copy.
3. Open **Game files** and choose **Repair** to apply the offline patch. Pick a profile and press **Play**. The launcher backs up your save before starting the game.

The download includes the desktop launcher, the patcher, and `eeh-core`. It runs with its bundled .NET runtime. The game and the launcher's artwork come from your own Steam installation.

## Play on Android

Use the Windows launcher's **Android Builds** section to import your own *Elements: Epic Heroes* 1.6.7 XAPK (build 914). **Export offline APK** signs a patched copy with your local signing key. Choose a separate APK and expansion file or include the expansion in a single APK. You'll need the Android SDK Build-Tools and Java to sign the export. [Android export details](launcher/ARCHITECTURE.md#export-the-offline-apk)

An offline campaign run cleared Borderland on an Android 9 emulator and saved the unlock for Spring of Life. The same run verified that purchases, skill upgrades, and supplies used in combat survive a restart. The game uses a 32-bit Unity runtime and needs a compatible Android device or emulator. Physical Android devices still need testing.

## Preview and edit mod assets in Unity

In **Tools → Unity mod workspace**, choose **Windows install** or **Android package**, choose a parent folder, and select **Export Unity project**. Add the new folder in Unity Hub with **Unity 6000.5.8f1**, open `Assets/Scenes/ModPreview.unity`, and press Play. Use the preview scene to try materials, textures, models, and your own scripts.

The export groups textures, meshes, audio, text, and fonts under `Assets/Extracted`. The asset index records the source and object ID of each file, and stable Unity asset IDs help preserve your references. The project starts with its own preview scene and scripts. The original game’s source project is separate. [Workspace details](launcher/ARCHITECTURE.md#export-a-unity-mod-workspace)

To try a texture edit on Android, keep the PNG at its original size and select the workspace when exporting an offline APK. You can also install an Android texture mod through **Mods** and choose its profile when exporting. [Supported texture formats and mod packaging](launcher/ARCHITECTURE.md#install-android-texture-mods-in-a-profile)

## What the launcher looks like

This tour opens Game files, Mods, Gameplay and graphics, Logs, and Settings. Game files can rebuild and verify the patch from the original assembly.

<img src="docs/media/launcher-tour.gif" width="820" alt="The launcher opens the Game files, Saves, Mods, Gameplay and graphics, Logs, and Settings panels">

The launcher keeps separate profiles and save backups, manages mod order, and offers optional ReShade. Tools can export textures, audio, models, text, and fonts from your game, preview textures, and check SDKs. Health shows the restoration benchmark and open issues when the installation has local restoration reports.

<details>
<summary>See the Health screen</summary>

<img src="docs/media/launcher-health.png" width="820" alt="Health shows the dated restoration score, category bars, and a note about newer test evidence">

</details>

## See a texture mod in the game

The demo loads two mods that replace the same village textures. Move one later in the list and its colors appear in the village. The launcher can put the original files back when you take the mod out.

<img src="docs/media/mods-later-wins.gif" width="640" alt="The village goes from its original colors to blue and red as the later texture mod changes">

## What changes on disk

The patch replaces `epic_Data/Managed/Assembly-CSharp.dll` and adds `EEHOffline.dll`. **Remove patch** restores the original assembly from the copy the launcher keeps as `Assembly-CSharp.dll.orig`. **Roll back** lets you restore a previous patch backup.

Your save uses the Windows registry and `eeh_local.db` under `LocalLow`. Launcher settings, profiles, and backups live in `%LOCALAPPDATA%\EEHRestoration\`.

## Build from source

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download) and point the build at your Steam copy. The offline helper builds against the game's `UnityEngine.dll`.

```powershell
git clone https://github.com/Scroungey21/EEH-Patcher-Launcher.git
cd EEH-Patcher-Launcher
$env:EEH_GAME_FOLDER = '<your game folder, the one that holds epic.exe>'
dotnet build "launcher/Launcher.Release.slnx" -c Release
dotnet run --project "launcher/App/EEH.Launcher.csproj" -c Release --no-build
```

For scripts, `eeh-core` prints JSON lines. Start with `patch-state` or `health`. See the [launcher developer notes](launcher/README.md) for the code layout and packaging command.

This is an unofficial, non-commercial fan restoration. *Elements: Epic Heroes* and its artwork belong to their respective owners. The screenshots show the game in use. The repository and release contain the launcher and patch sources or binaries, and you supply your own copy of the game. A project license has not been chosen.
