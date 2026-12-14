# EEH Restoration launcher

A Windows desktop launcher (.NET 10 and Avalonia 12) for the offline restoration of *Elements: Epic Heroes*. It finds the game, keeps the offline patch healthy, protects saves, manages mods, and starts the game. `eeh-core` is its console twin and runs the same actions.

- Build: `dotnet build "launcher/Launcher.Release.slnx"` (needs the .NET 10 SDK; outside the game folder set `EEH_GAME_FOLDER` to it, because the helper compiles against the game's own `UnityEngine.dll`). `launcher/Launcher.slnx` adds the tests, which are kept locally and not in the repository.
- Test (author's working copy only, `launcher/Tests/` is not tracked): `dotnet test "launcher/Launcher.slnx"`
- Check (author's working copy only, `launcher/tools/` is not tracked): `python launcher/tools/check_discipline.py` (exit 1 on any ERROR). Console: `dotnet run --project "launcher/Cli/EEH.Cli.csproj" -- --version`.
- Run: `dotnet run --project "launcher/App/EEH.Launcher.csproj"` opens the launcher window. The repository [README](../README.md) shows each screen and says how to install a release.
- Art and the Lithos font are never bundled. They are read from `%LOCALAPPDATA%\EEHRestoration\art\`, and the app degrades cleanly without them.
- Map: `launcher/ARCHITECTURE.md`. Specification: `launcher/BUILD_PROMPT.md`. Reasons: `launcher/DECISIONS.md`.
