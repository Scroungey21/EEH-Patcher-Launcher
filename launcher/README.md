# EEH Restoration launcher

A Windows desktop launcher (.NET 10 and Avalonia 12) for the offline restoration of *Elements: Epic Heroes*. It finds the game, keeps the offline patch healthy, protects saves, manages mods, and starts the game. `eeh-core` is its console twin and runs the same actions.

- Build: `dotnet build "launcher/Launcher.slnx"` (needs the .NET 10 SDK)
- Test: `dotnet test "launcher/Launcher.slnx"`
- Check: `python launcher/tools/check_discipline.py` (exit 1 on any ERROR). Console: `dotnet run --project "launcher/Cli/EEH.Cli.csproj" -- --version`.
- Run: `dotnet run --project "launcher/App/EEH.Launcher.csproj"`. It does not open a window yet: the project is at the Phase 0 skeleton.
- Art and the Lithos font are never bundled. They are read from `%LOCALAPPDATA%\EEHRestoration\art\`, and the app degrades cleanly without them.
- Map: `launcher/ARCHITECTURE.md`. Specification: `launcher/BUILD_PROMPT.md`. Reasons: `launcher/DECISIONS.md`.
