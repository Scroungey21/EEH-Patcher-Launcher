# AGENTS.md: EEH Restoration launcher

A .NET 10 + Avalonia 12 desktop launcher for the offline restoration of *Elements: Epic Heroes*, plus a console twin `eeh-core`.

Start here: `launcher/BUILD_PROMPT.md` (the specification), `launcher/ARCHITECTURE.md` (the map), `launcher/DECISIONS.md` (the reasons), `launcher/architecture-rules.json` (the contract).

## Commands (from the repository root)
The development commands below (`Launcher.slnx`, the tests, the checker, the release script) need `launcher/Tests/` and `launcher/tools/`, which git does not track: they exist only in the author's working copy. In a clean clone use the clean-clone line, the last one here; `Launcher.slnx` does not load there because it lists the test projects.
- Build: `dotnet build "launcher/Launcher.slnx"`. Always pass the full solution path, because the repository root holds other C# projects.
- Test: `dotnet test "launcher/Launcher.slnx"`
- Check: `python launcher/tools/check_discipline.py` (`--map` prints every file with its WHAT). It must report 0 errors.
- Console: `launcher/Cli/bin/Debug/net10.0/eeh-core.exe <command> [--json-args <json>]`
- Release (2026-12-13): `python -B launcher/tools/build_release.py --output <empty folder>` builds the self-contained win-x64 folder, `EEH-Launcher-v<version>-win-x64.zip` and `SHA256SUMS.txt` (the exact `dotnet publish` commands are in BUILD_PROMPT section 13, so they survive without the untracked script). The version is `<LauncherVersion>` in `launcher/Directory.Build.props`; never pass `-p:Version`.
- Clean clone (end user): `dotnet build "launcher/Launcher.Release.slnx"` (Core, Cli, App, no tests). Outside the game folder, set `EEH_GAME_FOLDER` to it first: the helper compiles against the game's own `UnityEngine.dll`.

## What git tracks
The root `.gitignore` is a whitelist: `README.md`, `docs/`, `launcher/` (without `launcher/Tests/`, `launcher/tools/`, `launcher/releases/`, `launcher/concept/assets/`), `patcher/IlPatcher/IlPatcher.csproj` and `Program.cs`, and `OfflineHelper/`. The tests, the checker, `restoration/`, research folders and root scripts stay on disk, untracked. Add a path to the whitelist only if an end user needs it to build or run the launcher.

## Rules
- Put every file in exactly one role folder and follow the import directions in `launcher/architecture-rules.json`.
- Give every file the header (FILE, WHAT, ROLE, TALKS TO) and the three banners SETUP, FUNCTIONS, RUN, in that order.
- Use one owned type per file and PascalCase full-word names. An `.axaml` + `.axaml.cs` pair is one owner.
- Keep functions to about 30 lines and files to about 400.
- Keep Rules pure: pass time and ids in, and never touch files, the registry, processes or the network.
- Screens never touch files, the registry or processes. They call actions.
- Every colour, brush and font comes from `Design/Tokens.axaml`. Animate only RenderTransform and Opacity.
- Pin package versions only in `launcher/Directory.Packages.props`.
- Update `launcher/ARCHITECTURE.md` and `launcher/DECISIONS.md` in the same change as the code.

## Do not
- Commit, push, or change git config unless the user asks.
- Modify the game folder, `epic_Data`, `Assembly-CSharp*.dll`, the real save (the registry key `HKCU\Software\Zadzen Games\Elements: Epic Heroes` and the LocalLow folder with `eeh_local.db`), `restoration/tools/*` or `restoration/backups/*`, except in a run the user or the phase plan approved by name (for Phase 3: the Integrate demo, the Verify re-run and the one `saveload.py all` run; `restoration/tools/eeh/saveguard.py` and `core.py` only for the harness handover). Development, tests and reviews use scratch keys under `HKCU\Software\EEHRestorationTest\<unique>` and scratch folders (`launcher/Tests/TestSaveLocation.cs`), and delete them afterwards; a read-only `reg export` of the real key is allowed.
- Start the real `epic.exe`, or rename the real ReShade `d3d9.dll`, outside the Phase 4 runs approved by name (the Integrate demo and the Verify stage's single `--real` re-run of `launcher/Tests/Smoke/play_smoke.py`, each starting with no `epic.exe` running and ending with the save put back identical and the game folder as found). Every other test, build, review and fix starts the fake test game (`launcher/Tests/FakeGame/`, through `launcher/Tests/Actions/FakeGameFixture.cs` or the smoke's fake install) and stops only the processes it started.
- Deploy mods into the real game folder, or start the real `epic.exe` for mods, outside the Phase 6 runs approved by name (user, 2026-12-12; plan H13 and H14): only the Integrate stage (at most 4 real launches) and the Verify stage (at most 2) through `launcher/Tests/Smoke/mods_smoke.py --real`, each launch counted in the persistent budget file BEFORE it starts; every replaced file is backed up first, the ReShade `d3d9.dll` may be switched off and back, `epic_Data/output_log.txt` is copied aside and put back, and the run ends as found: a zero-mod reconcile, every game file byte-identical to the preflight, the save put back identical, the demo mods uninstalled and Main's mods list empty. Builders, reviewers and fix stages use scratch game copies, the fake game, scratch saves and scratch data folders (`EEH_DATA_FOLDER`), never the real data folder.
- Read, print or copy `re-agent.yaml`.
- Bundle, commit or upload `launcher/concept/assets/` or any publisher art or Lithos. The app reads them from `%LOCALAPPDATA%\EEHRestoration\art\` at runtime.
- Close Steam or any process the launcher did not start.
- Build anything BUILD_PROMPT marks [ASK].

## Before saying done
Build with 0 errors, run the tests and the checker, start the app and see the feature working. Report plainly what was not run.
