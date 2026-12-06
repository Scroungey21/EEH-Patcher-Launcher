# Architecture: EEH Restoration launcher

The human map of `launcher/`. The machine-readable contract is `launcher/architecture-rules.json`, the full specification is `launcher/BUILD_PROMPT.md`, and the reasons behind each choice are in `launcher/DECISIONS.md`. State on 2026-12-06: Phase 0, stage 4 (app shell and spike, with the review fixes). The solution builds, the checker passes and `eeh-core --version` works. The Avalonia window opens: art layer, glass nav rail with name tag, platform switch, window controls, the Home placeholder and one panel host with a placeholder line per screen. No screen does real work yet.

## 1. Contract

Style: **functional core, imperative shell**. One .NET 10 solution has three projects (core library, Avalonia app, console CLI) plus tests.

| Role | Project | Folder | Holds | May import |
|---|---|---|---|---|
| `Shapes` | Core | `launcher/Core/Shapes/` | records: Install, PatchState, Profile, ModManifest, Backup, ProgressLine, ActionResult, ErrorCode | nothing |
| `Rules` | Core | `launcher/Core/Rules/` | pure decisions (patch state from hashes, load order, conflicts, dependencies, flag file content, manifest validation) | Shapes |
| `Connections` | Core | `launcher/Core/Connections/` | one file per outside thing (file system, registry, process, zip, IlPatcher, http, UnityPy, Windows settings, the data folder) | Shapes |
| `Actions` | Core | `launcher/Core/Actions/` | one file per action group (Install, Patch, Saves, Profiles, Mods, Play, Tools, Health, plus the app-only Appearance group); the only place rules and connections meet | Rules, Connections, Shapes |
| `Cli` | Cli | `launcher/Cli/` | `eeh-core`: argument parsing and JSON-line output, no logic of its own | Actions, Shapes |
| `Screens` | App | `launcher/App/Screens/`, plus the `launcher/App/` root (the stage) | one screen per `.axaml` + `.axaml.cs` pair; the stage hosts the art layer, top bar, Home and the panels | Actions, Design, Shapes |
| `Design` | App | `launcher/App/Design/` | tokens, spring, glass, data-folder fonts, shared controls | Shapes |
| `Tests` (relaxed) | Tests | `launcher/Tests/` | rule tests, headless screen tests, per-phase smoke scripts | anything |

Forbidden in `Rules`: the clock, randomness, new ids, files, the registry, processes, the network and `Environment`. Time and ids are passed in. Forbidden in `Screens`: `System.IO`, `Microsoft.Win32` and `System.Diagnostics.Process`. Forbidden in `Design`: files, directories and paths, the registry, processes, the network and `Environment` (it may still use `MemoryStream` and `Stopwatch`). The exact patterns are in `launcher/architecture-rules.json`.

The file rules in five lines:
1. A file owns one thing (one type, one screen or one outside system). An `.axaml` + `.axaml.cs` pair counts as one owner.
2. Names are full words in PascalCase (Python: snake_case). No `utils`, `helpers` or `common`, and no abbreviations outside the allowed list.
3. Every file starts with the header (FILE, WHAT, ROLE, TALKS TO) and has three banners in order: SETUP, FUNCTIONS, RUN.
4. A function runs about 30 lines at most and a file about 400, unless a `WHY LONG:` comment justifies more.
5. The checker must report 0 errors after every change.

## 2. Folder map

- `launcher/`: `launcher/BUILD_PROMPT.md`, `launcher/ARCHITECTURE.md`, `launcher/AGENTS.md`, `launcher/DECISIONS.md`, `launcher/README.md`, `launcher/architecture-rules.json`, `launcher/Launcher.slnx`, `launcher/Directory.Packages.props`
- `launcher/concept/` (reference only, never shipped): `launcher/concept/launcher-concept.html`, `launcher/concept/fill_snapshot.py`, `launcher/concept/extract_art.py`. Its `assets/` subfolder holds extracted publisher art. It is gitignored and the app never bundles it.
- `launcher/Core/`: `launcher/Core/EEH.Core.csproj`
  - `launcher/Core/Shapes/`: `launcher/Core/Shapes/ErrorCode.cs` (the one enum of error codes, with JSON wire names), `launcher/Core/Shapes/ActionError.cs`, `launcher/Core/Shapes/ActionResult.cs`, `launcher/Core/Shapes/ProgressLine.cs`, `launcher/Core/Shapes/ArtAssets.cs` (the art and Lithos bytes read from the data folder, null when missing), `launcher/Core/Shapes/SystemAppearance.cs` (Windows animation and transparency settings)
  - `launcher/Core/Rules/`: empty
  - `launcher/Core/Connections/`: `launcher/Core/Connections/DataFolderConnection.cs` (`%LOCALAPPDATA%\EEHRestoration\`: reads art files, appends to `launcher.log`), `launcher/Core/Connections/SystemAppearanceConnection.cs` (`SPI_GETCLIENTAREAANIMATION` and the HKCU `EnableTransparency` value)
  - `launcher/Core/Actions/`: `launcher/Core/Actions/HealthActions.cs` (the Health group; holds `GetVersion` for now), `launcher/Core/Actions/AppearanceActions.cs` (the Appearance group: `ReadArt`, `ReadSystemAppearance`, `RecordObservation`; app only, no CLI command)
- `launcher/Cli/`: `launcher/Cli/EEH.Cli.csproj`, `launcher/Cli/Program.cs`
- `launcher/App/`: `launcher/App/EEH.Launcher.csproj`, `launcher/App/Program.cs` (entry point), `launcher/App/App.axaml` (resources and styles), `launcher/App/App.axaml.cs` (start-up, display font, system appearance, frame timing), `launcher/App/MainWindow.axaml` (the stage layout), `launcher/App/MainWindow.axaml.cs` (panel motion, theme, platform, window dragging)
  - `launcher/App/Screens/`: empty (each screen is still a placeholder line inside `launcher/App/MainWindow.axaml.cs`)
  - `launcher/App/Design/`: `launcher/App/Design/Tokens.axaml` (every concept token), `launcher/App/Design/Icons.axaml` (the icon paths), `launcher/App/Design/Spring.cs` (spring motion, reduced motion, frame measuring), `launcher/App/Design/GlassSurface.cs` (glass: pre-blurred art, tint, rim), `launcher/App/Design/DataFolderFonts.cs` (Lithos as a font collection), `launcher/App/Design/ArtLayer.axaml` and `launcher/App/Design/ArtLayer.axaml.cs` (key art, blurred copy, shades, no-art gradient, and `PaintBackdrop`: what the glass sees), `launcher/App/Design/CoverImage.cs` (an image drawn like CSS `object-fit: cover`), `launcher/App/Design/NavRail.axaml` and `launcher/App/Design/NavRail.axaml.cs` (rail, teal indicator, name-tag placement), `launcher/App/Design/NameTag.cs` (the glass name tag), `launcher/App/Design/SegmentedControl.cs` (equal segments with a sliding thumb), `launcher/App/Design/IconGlyph.cs` (draws one icon path), `launcher/App/Design/FocusRingRadius.cs` (the focus ring's corner radius: the button's plus 4)
- `launcher/Tests/`: `launcher/Tests/EEH.Tests.csproj`, `launcher/Tests/HeadlessTestApplication.cs` (starts the App headless for `[AvaloniaFact]` tests)
  - `launcher/Tests/Shapes/`: `launcher/Tests/Shapes/ErrorCodeTests.cs`, `launcher/Tests/Shapes/ActionResultTests.cs`, `launcher/Tests/Shapes/ProgressLineTests.cs`
  - `launcher/Tests/Actions/`: `launcher/Tests/Actions/HealthActionsTests.cs`
  - `launcher/Tests/Cli/`: `launcher/Tests/Cli/ProgramTests.cs`
  - `launcher/Tests/Design/`: `launcher/Tests/Design/TokenParityTests.cs` (concept CSS tokens against Tokens.axaml)
  - `launcher/Tests/Screens/`: `launcher/Tests/Screens/StageTests.cs` (nav selection and name tag, panel and Escape, theme shortcut, accessibility tokens)
- `launcher/tools/`: `launcher/tools/check_discipline.py` (the checker)
- Outside the repository, at run time: `%LOCALAPPDATA%\EEHRestoration\art\` (key-art.jpg, key-art-blur.jpg, play-button.png, close-button.png, hero-warrior.png, lithos.ttf; copied there by hand for the demo, never bundled) and `%LOCALAPPDATA%\EEHRestoration\launcher.log`.

## 3. Where do I find...?

| I want to change | Go to |
|---|---|
| a package version | `launcher/Directory.Packages.props` (versions live here only) |
| which projects build together | `launcher/Launcher.slnx` |
| project settings (target framework, nullable, implicit usings) | the project's `.csproj`: `launcher/Core/EEH.Core.csproj`, `launcher/Cli/EEH.Cli.csproj`, `launcher/App/EEH.Launcher.csproj`, `launcher/Tests/EEH.Tests.csproj` |
| the console entry point (`eeh-core`), its command table, argument rules and exit codes | `launcher/Cli/Program.cs`, `Commands` in SETUP, `Run` and `Execute` |
| the core version number | `<Version>` in `launcher/Core/EEH.Core.csproj`; read by `GetVersion` in `launcher/Core/Actions/HealthActions.cs` |
| an error code or its JSON wire name | `launcher/Core/Shapes/ErrorCode.cs` (one enum, one `JsonStringEnumMemberName` per member) |
| the exact shape of a JSON result or progress line | `launcher/Core/Shapes/ActionResult.cs`, `launcher/Core/Shapes/ProgressLine.cs` (attributes name and order the properties); locked by `launcher/Tests/Shapes/ActionResultTests.cs` |
| a rule of the checker | `launcher/tools/check_discipline.py`, one `check_<name>` function per rule; thresholds and patterns come from `launcher/architecture-rules.json` |
| the desktop entry point | `launcher/App/Program.cs`, `Main` |
| which role may import which, the forbidden patterns, the size limits, the banned words | `launcher/architecture-rules.json` |
| why something is the way it is | `launcher/DECISIONS.md` |
| a colour, brush, size, time or font token | `launcher/App/Design/Tokens.axaml` (change the concept first; `launcher/Tests/Design/TokenParityTests.cs` fails until both agree) |
| a colour written inline in the concept's rules (Play, indicator, shades) | the component section of `launcher/App/Design/Tokens.axaml` |
| which tokens reduced transparency or high contrast replace | `ReducedTransparencyTokens` and `HighContrastTokens` in `launcher/App/App.axaml.cs` |
| spring damping or response, the frame substep and cap | `launcher/App/Design/Spring.cs`, constants in SETUP |
| the panel motion (lift, shrink), the placeholder lines, the title size | SETUP of `launcher/App/MainWindow.axaml.cs` |
| the nav order, item names and icons | `launcher/App/Design/NavRail.axaml` (the `Tag` is the screen key, `AutomationProperties.Name` is the tag text) |
| an icon shape | `launcher/App/Design/Icons.axaml` |
| how glass looks (tint, top edge, rim, shadow) | `launcher/App/Design/GlassSurface.cs` and the Glass tokens |
| a button's look, hover, pressed scale or focus ring | `launcher/App/App.axaml` (`BareButton` theme, the class styles and the reduced-motion style); the ring radius is `launcher/App/Design/FocusRingRadius.cs` |
| which art files are read and from where | `launcher/Core/Actions/AppearanceActions.cs` (file names) and `launcher/Core/Connections/DataFolderConnection.cs` (folder) |
| how the motion and transparency settings are read | `launcher/Core/Connections/SystemAppearanceConnection.cs` |
| the launcher log | `%LOCALAPPDATA%\EEHRestoration\launcher.log`, written by `AppendLogLine` in `launcher/Core/Connections/DataFolderConnection.cs` |

## 4. Flows

| Trigger | Entry point | Steps in order | Reads | Writes |
|---|---|---|---|---|
| Build | `dotnet build launcher/Launcher.slnx` | MSBuild reads `launcher/Directory.Packages.props`, builds Core, then Cli, App and Tests | the project files | `bin/` and `obj/` under each project (gitignored) |
| Run `eeh-core version` or `eeh-core --version` | `launcher/Cli/Program.cs` `Main`, then `Run`, then `Execute` | `Execute` maps `--version` to `version`, looks the command up in `Commands`, checks the extra arguments, calls `HealthActions.GetVersion`, and `Run` writes one JSON result line and returns the exit code (0 ok, 1 not ok) | the assembly informational version | stdout: one line `{"type":"result","ok":true,"data":{"version":"..."}}` |
| Run `eeh-core` with an unknown command, no command or bad arguments | the same | the result is `ok:false` with `UNKNOWN_COMMAND` or `INVALID_ARGUMENT`; an exception inside an action becomes `INTERNAL` | nothing | stdout: one error result line, exit code 1 |
| Check the contract | `python launcher/tools/check_discipline.py` | `main` reads `launcher/architecture-rules.json`, `collect_files` walks `launcher/`, `compute_talks` fills the TALKS TO sets, `check_file` runs the checks of each file, `check_architecture_doc` compares this file with the disk, `print_findings` prints and returns 1 on any ERROR | every file under `launcher/` except `concept`, `bin` and `obj` | stdout only |
| List every file with its WHAT | `python launcher/tools/check_discipline.py --map` | `print_map` | the same | stdout only |
| Start the launcher | `launcher/App/Program.cs` `Main`, then `App.OnFrameworkInitializationCompleted` | `StartStage`: `AppearanceActions.ReadArt` reads the six art files through `DataFolderConnection.ReadArtFile` into `ArtAssets`; `RegisterDisplayFont` hands the Lithos bytes to `DataFolderFonts.Register` and sets `FontDisplay`; `new MainWindow(art)` decodes the pictures (`ArtLayer.Load`) and shows the sprites or their vector fallbacks; `ApplySystemAppearance` runs; on `Opened`, `MainWindow.PrepareFirstOpen` draws the panel, blurred layer and Home once at an imperceptible opacity so the first open does not hitch | the data folder's `art\`, the Windows settings | `launcher.log` (one line per file, the font outcome, the appearance) |
| Choose a rail item | `NavRail.OnItemClick` raises `ItemChosen` | `MainWindow.ShowScreen(key)`: `NavRail.Select` moves the class `selected`, springs the teal indicator and rests the name tag under it; for any key but Home, `FillPanel` sets title and line and the panel, blur and Home springs move to open; Home moves them back to closed | nothing | nothing |
| Hover or Tab over the rail | `PointerEntered` / `GotFocus` (Tab or arrows only) on a rail button | `NavRail.PlaceTag` centres the tag under the item (left edge at least -16); leaving the rail or its focus calls `RestTag` | nothing | nothing |
| Close the panel | the close button, Escape (`MainWindow.OnKeyDown`) or the Home item | `ShowScreen("home")`: the panel returns along its opening path (opacity, lift -18, scale .97), the art crossfades back to sharp | nothing | nothing |
| Flip the theme | Ctrl+Shift+L, or the Dark / Light / System switch in the Settings panel | `MainWindow.SetTheme` sets the window's `RequestedThemeVariant` from `ThemeFor` (System reads the Windows app mode from `PlatformSettings` and is re-applied on `ColorValuesChanged`); themed brushes follow through `DynamicResource` | the Windows app mode (System only) | nothing |
| Windows motion, transparency or contrast changes | window `Activated` and `PlatformSettings.ColorValuesChanged` | `App.ApplySystemAppearance`: `AppearanceActions.ReadSystemAppearance` (SPI + registry) and Avalonia's `ContrastPreference`; calls `MainWindow.SetReducedMotion` (the Spring flag and the `reduced-motion` class that drops the pressed scale) and `ApplyAccessibilityTokens` writes the override brushes into the App's theme dictionaries | the Windows settings | `launcher.log` when the result changed |
| Frame-timing spike | window `Opened` | `Spring.MeasureFrames` collects `RequestAnimationFrame` timestamps for 2 s; `App.RecordFrames` logs median, mean, min, max | nothing | one `launcher.log` line |
| Any user action (planned, BUILD_PROMPT 7.1) | a screen in `launcher/App/Screens/<Name>Screen.axaml.cs` | the screen calls an action in `launcher/Core/Actions/<Group>Actions.cs`, which asks rules for decisions and connections for outside work; progress arrives through `IProgress<ProgressLine>`, then one `ActionResult` | as the action needs | as the action needs |
| The same action from the console (partly built) | `launcher/Cli/Program.cs` | parses `<command> [--json-args <json>]`, calls the same action, and writes JSON lines. Only the final `result` line exists so far; `progress` (`launcher/Core/Shapes/ProgressLine.cs`) is a shape without a writer, and `log` lines are not built | the same | the same |

## 5. How do I add a new...?

- **Shape:** add `launcher/Core/Shapes/<Name>.cs`, one record per file, namespace `EEH.Core.Shapes`, with no imports from other roles.
- **Rule:** add `launcher/Core/Rules/<Noun>Rules.cs`, namespace `EEH.Core.Rules`. Take time and ids as parameters. Add a test in `launcher/Tests/<Noun>RulesTests.cs`.
- **Connection (an outside system):** add `launcher/Core/Connections/<System>Connection.cs`. It is the only file that reads that system's settings or opens its client. Write one log line per outside call. Add `using System.IO;` explicitly, because it is removed from the implicit usings.
- **Action:** add a method to the group file `launcher/Core/Actions/<Group>Actions.cs` (the first one is `launcher/Core/Actions/HealthActions.cs`). Return `ActionResult.Success(...)` or `ActionResult.Failure(...)`. Add an error code to `launcher/Core/Shapes/ErrorCode.cs` if needed, with a `JsonStringEnumMemberName` and a row in `launcher/Tests/Shapes/ErrorCodeTests.cs`. Then add one line to `Commands` in `launcher/Cli/Program.cs` and a test in `launcher/Tests/Cli/ProgramTests.cs`.
- **Screen:** add `launcher/App/Screens/<Name>Screen.axaml` and `.axaml.cs` as one owner. Every colour comes from Tokens and every control gets an `AutomationProperties.Name` and a `:focus-visible` style. Add a headless test. The checker wants the header and the three banners (as XML comments) in both files of the pair, each file naming the other in TALKS TO. A file that uses another control or screen lists both of that control's files (`.axaml` and `.axaml.cs`) in TALKS TO. An `.axaml` with `x:Class` must have its `.axaml.cs`; a resource dictionary without `x:Class` (such as Tokens) may stand alone.
- **Shared control:** add it to `launcher/App/Design/` only when two or more screens use it.
- **Package:** add a `PackageVersion` to `launcher/Directory.Packages.props` and a version-less `PackageReference` to the project, then log it in `launcher/DECISIONS.md`.
- **Run, test, check:** `dotnet build "launcher/Launcher.slnx"`, then `dotnet test "launcher/Tests/EEH.Tests.csproj"`, then `python launcher/tools/check_discipline.py`. Run the console with `dotnet run --project launcher/Cli/EEH.Cli.csproj --no-build -- version`.

## 6. Known limits

- Core does not reference the `patcher/IlPatcher` sources yet. That arrives in Phase 2 (BUILD_PROMPT 9, 11).
- The checker `launcher/tools/check_discipline.py` reads C# and AXAML with regular expressions, not a compiler. Its header lists its limits. The ones that matter most: TALKS TO is computed from file-name words, x:Name controls and file names written in C# string literals; a same-spelled unrelated word can add a false entry, and reflection is invisible. Forbidden patterns are name patterns, not resolved symbols: an alias or `using static` gets around them. Its header lists exactly what is an ERROR and what is only a WARN (function length, nesting, mutable statics, file size).
- `launcher/Cli/Program.cs` validates `--json-args` as JSON but passes it to no action yet, because the one action (`version`) takes none. The `log` JSON line shape does not exist yet.
- The data-folder tension is settled (see `launcher/DECISIONS.md`): the stage reads the bytes through `AppearanceActions` and hands the `ArtAssets` record to Design, which decodes in memory and reads no file itself; the Design forbidden list now checks that.
- Screens are placeholders: one line per screen inside `launcher/App/MainWindow.axaml.cs`. `launcher/App/Screens/` fills from Phase 1. Play and the Android platform do nothing yet beyond the Home line.
- Glass samples a pre-blurred copy of the key art (the concept's approach), not the pixels actually behind it, so glass over the open panel still shows the art, not the panel. The sample includes the blurred layer's scale and crossfade and the shades, but not the concept's `saturate(160%)` (deferred to extract-art, see `launcher/DECISIONS.md`).
- Reduced motion, transparency and contrast are read at start, on window activation and on Avalonia's colour-change event; there is no `WM_SETTINGCHANGE` hook, so a change made while the launcher stays focused shows on the next activation. Contrast is read in the stage, not in a connection (Core has no Avalonia reference); Avalonia caches it, and the High value has not been observed yet.
- No single-instance guard yet.
- The app is Windows-only (Win32 settings, the registry save). The Android item in section 5 means managing the Android game build from this PC.
- Scale-ready (Azure) rules do not apply: this is a single-user desktop app with no shared store (see `launcher/DECISIONS.md`).
