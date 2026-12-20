# EEH Restoration launcher

A Windows desktop launcher (.NET 10 and Avalonia 12) for the offline restoration of *Elements: Epic Heroes*. It finds the game, keeps the offline patch healthy, protects saves, manages mods, and starts the game. `eeh-core` is its console twin and runs the same actions.

- Build: `dotnet build "launcher/Launcher.Release.slnx"` (needs the .NET 10 SDK; outside the game folder set `EEH_GAME_FOLDER` to it, because the helper compiles against the game's own `UnityEngine.dll`). `launcher/Launcher.slnx` adds the tests, which are kept locally and not in the repository.
- Test (author's working copy only, `launcher/Tests/` is not tracked): `dotnet test "launcher/Launcher.slnx"`
- Check (author's working copy only): `python launcher/tools/check_discipline.py` (exit 1 on any ERROR). Console: `dotnet run --project "launcher/Cli/EEH.Cli.csproj" -- --version`.
- Run: `dotnet run --project "launcher/App/EEH.Launcher.csproj"` opens the launcher window. The repository [README](../README.md) shows each screen and says how to install a release.
- Art and the Lithos font are never bundled. They are read from `%LOCALAPPDATA%\EEHRestoration\art\`, and the app degrades cleanly without them.
- Package a self-contained Windows ZIP from this checkout with `python -B launcher/tools/build_release.py --output launcher/releases/EEH-Launcher-v0.0.9a`. The first build needs the .NET 10 SDK and Python 3. The ZIP includes the app, CLI, patch tools, project license, a link to the release source, and dependency notices. Set `EEH_GAME_FOLDER` as for a source build and keep the output folder fresh.
- Read local restoration evidence with `eeh-core health` or open **Health** in the launcher. The published project benchmarks are included in the launcher. Health uses the selected installation’s `restoration/data` benchmark when available, and identifies the dated published snapshot when local evidence is missing or unreadable.
- Create a reusable Android texture ZIP from edited local workspace PNGs in **Tools → Create texture mod → Android ZIP**, then install it from **Mods**. The CLI command is `eeh-core unity-texture-package --json-args '{"workspace":"D:/Mod workspace","output":"D:/my-mod.zip","id":"com.author.my-mod","name":"My texture mod","version":"1.0.0"}'`.
- Build a local Windows texture mod in **Tools → Create texture mod → Windows local mod**, then enable it from Mods. The CLI command is `eeh-core unity-install-windows-textures --json-args '{"workspace":"D:/Mod workspace","path":"D:/Game","id":"com.author.my-mod","name":"My texture mod","version":"1.0.0"}'`.
- Map: `launcher/ARCHITECTURE.md`. Specification: `launcher/BUILD_PROMPT.md`. Reasons: `launcher/DECISIONS.md`.
