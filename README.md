# Elements: Epic Heroes, offline

Build a party, head out from Riverfall, and play *Elements: Epic Heroes* offline again.

**[Download the Windows launcher](../../releases/latest)**

![The party back in town by the Riverfall portal](docs/media/game-town.jpg)

## Play

- **Windows:** Point the launcher at your Steam copy, choose **Game files → Repair**, then hit **Play**. **Remove patch** puts the original game files back.
- **Android:** Import your own 1.6.7 XAPK in **Android Builds** and [export an offline APK](launcher/ARCHITECTURE.md#export-the-offline-apk). You can check device compatibility right in the export form. You’ll need a device or emulator that can run 32-bit apps.

The launcher can back up saves, manage mods, and [export a Unity workspace](launcher/ARCHITECTURE.md#export-a-unity-mod-workspace) for editing assets. In **Tools**, you can browse and inspect the workspace or turn edited textures into a local Windows mod or Android ZIP. [Build it from source](launcher/README.md).

## How much has been tested?

![Offline benchmark, December 27, 2026. Windows scores 29.87 out of 100 with 31.53% test coverage. Android scores 28.91 out of 100 with 33.40% test coverage.](docs/media/offline-benchmark.webp)

On Android 11 x86, a guest save survived a restart. Clearing app storage sent the game back to the tutorial. Open **Health** in [v0.0.9g](../../releases/tag/v0.0.9g) to see both scores.

## See it in action

<img src="docs/media/launcher-tour.gif" width="820" alt="Full launcher tour covering Home, Game files, Saves and profiles, Mods, and Gameplay and graphics. It also shows Tools and Unity export, Health, Logs, Settings, and Android import and offline APK export.">

<details>
<summary>Watch a village texture mod</summary>

![The village changes from its original colors to blue and red as the texture mods switch](docs/media/mods-later-wins.gif)

</details>

*Unofficial fan patch. Bring your own copy of the game.*

The project’s own code uses [GPL-3.0-only](LICENSE). Game files, game artwork, and third-party libraries keep their own terms.
