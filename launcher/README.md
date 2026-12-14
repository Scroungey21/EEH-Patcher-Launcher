# EEH Restoration launcher

A Windows desktop launcher (.NET 10 and Avalonia 12) for the offline restoration of *Elements: Epic Heroes*. It finds the game, keeps the offline patch healthy, protects saves, manages mods, and starts the game. `eeh-core` is its console twin and runs the same actions.

- Build: `dotnet build "launcher/Launcher.Release.slnx"` (needs the .NET 10 SDK; outside the game folder set `EEH_GAME_FOLDER` to it, because the helper compiles against the game's own `UnityEngine.dll`). `launcher/Launcher.slnx` adds the tests, which are kept locally and not in the repository.
- Test (author's working copy only, `launcher/Tests/` is not tracked): `dotnet test "launcher/Launcher.slnx"`
- Check (author's working copy only): `python launcher/tools/check_discipline.py` (exit 1 on any ERROR). Console: `dotnet run --project "launcher/Cli/EEH.Cli.csproj" -- --version`.
- Run: `dotnet run --project "launcher/App/EEH.Launcher.csproj"` opens the launcher window. The repository [README](../README.md) shows each screen and says how to install a release.
- Art and the Lithos font are never bundled. They are read from `%LOCALAPPDATA%\EEHRestoration\art\`, and the app degrades cleanly without them.
- Package a self-contained Windows ZIP from this checkout with `python -B launcher/tools/build_release.py --output launcher/releases/EEH-Launcher-v0.0.5`. The first build needs the .NET 10 SDK and Python 3. The ZIP includes the app, CLI, patch tools and dependency notices. Set `EEH_GAME_FOLDER` as for a source build and keep the output folder fresh.
- Read local restoration evidence with `eeh-core health` or open **Health** in the launcher. This works when the selected installation has `restoration/data` reports.
- Map: `launcher/ARCHITECTURE.md`. Specification: `launcher/BUILD_PROMPT.md`. Reasons: `launcher/DECISIONS.md`.
