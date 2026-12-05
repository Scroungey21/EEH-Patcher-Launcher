# Build prompt: EEH Restoration launcher

To Claude Code (or any agentic builder): read this whole document before writing any code. It is written to you. Sections are numbered; later sections point back by number. When this document and your instinct disagree, this document wins; when this document is silent, follow §2.

Written 2026-12-05 from the restoration project's state on that date (benchmark 12.15/100, see `restoration/docs/BENCHMARK.md`).

---

## 1. What you are building

A standalone desktop launcher for the offline restoration of *Elements: Epic Heroes* (Unity 4.6.3f1, Windows, 32-bit Direct3D 9; publisher servers are gone). It finds the game, keeps the offline patch healthy, protects saves, manages mods and optional enhancements, and starts the game, coming back to the foreground when the game closes.

- **Users:** one person on one PC, playing alone, offline. No accounts, no telemetry, no servers of ours.
- **Platforms:** Windows first. Android is a second platform shown in the same app (§5.1) whose pipeline starts only once the APK is provided (ISS-012). Linux via Proton is a stretch goal, not a requirement.
- **Non-goals:** no online play, no store, no auto-update of the game, no cloud saves. The launcher never contacts the network except when the user refreshes a mod repository (§5.4, §6.6).

## 2. Uncertainty tags (only these two)

- **[DEFAULT]** a reasonable choice already made. Build it. If you want to deviate, say so in your phase report (§13) before you do.
- **[ASK]** stop and ask the user. Do not guess, do not build a placeholder that hard-codes a guess.

Anything untagged is a requirement.

## 3. Ground truth already in this repo (reuse, never rewrite blindly)

| Thing | Where | What it does today |
|---|---|---|
| IL patcher | `patcher/IlPatcher/Program.cs` (.NET 10, Mono.Cecil) | `IlPatcher <orig> <out> [--report json]`: reads `epic_Data/Managed/Assembly-CSharp.dll.orig`, writes a patched copy, reports per-patch status and SHA-256. Refuses src == dst. 82 patches. |
| Offline helper | `OfflineHelper/` (net35, `EEHOffline.dll`) | In-process local server (`LocalServer.Dispatch`), `NetGuard` (blocks http/https `WWW`), `SaveManager`, `TestDriver` (inert unless `eeh_test/scenario.txt` exists). |
| Save protection | `restoration/tools/eeh/saveguard.py` | Export/import of the registry save (`HKCU\Software\Zadzen Games\Elements: Epic Heroes`) and `%USERPROFILE%\AppData\LocalLow\Zadzen Games\Elements_ Epic Heroes\eeh_local.db`; `reset_save` (backup first); crash-recovery sentinel `runs/.guard_active`. |
| Deploy and rollback | `restoration/tools/deploy.py` | Backs up live DLLs to `restoration/backups/live_<timestamp>/`, copies the staged build, `--rollback <dir>`. |
| Build verification | `restoration/tools/verify_build.py` | Rebuilds patcher + helper, re-patches into staging, proves byte-identity with the live DLLs. |
| Evidence ledger | `restoration/data/results.jsonl`, `restoration/tools/eeh/ledger.py` | Append-only test results. Inventory and benchmark are derived from it only. |
| Patch classes | `restoration/data/patch_classes.json` | Class, reason and `toggle` per patch. Gameplay modifications are `toggle: false` today (ISS-005). |
| Baseline | `restoration/backups/baseline_*/game_files_manifest.json` | SHA-256 of the 156 files of the game folder as it was when the restoration started (2026-12-05). Not the pristine Steam install: its `Assembly-CSharp.dll` is an earlier patched build (`722341E5...`) and `mainData` was already altered (ISS-007). The pristine assembly is `Assembly-CSharp.dll.orig` (`B1FE16AB...`). |
| Concept GUI | `launcher/concept/launcher-concept.html` | The literal visual and interaction reference (§4.1). |

Facts you will need: the game exe is `epic.exe`; a first launch shows Unity's "Configuration" dialog (ISS-009); ReShade is installed as `d3d9.dll` next to the exe and can delay quitting (ISS-015); Steam may be running but is never required, and the launcher must never close it.

## 4. Design direction

### 4.1 The concept is the implementation reference
`launcher/concept/launcher-concept.html` is not a mood board. Layout, screen list, wording, tokens, motion values and states are to be reproduced. Any deviation is listed in the phase report with a reason. Its actions are simulated and its numbers are a dated snapshot (`launcher/concept/fill_snapshot.py`); the real app reads live data (§7).

### 4.2 Governing skills
- **The look is a game launcher, not a utility** (user direction, 2026-12-05). The model is the HoYoverse and Riot launchers: the home screen is one full-bleed piece of the game's own key art with **Play at the bottom left**. The other screens are **icons at the top left** that show their name when hovered, focused or selected. The materials are Apple's **opaque + glass** pair. The user also named the Dusklight launcher as a reference, but it could not be found, so it is not reflected yet [ASK for a link].
- **The game's own visual language comes first** (§4.4): its key art, its Lithos display face, its teal stone buttons and stone rims, its rust buttons, its gold rules and its hero portraits. Invented decoration is avoided.
- **`/apple-design`** governs feel and materials:
  - Respond on pointer-down.
  - Use interruptible, critically damped springs: `damping 1.0, response 0.35 s` by default, and `damping 0.8, response 0.3 s` only after a drag release. Integrate in real elapsed time so a slow frame catches up instead of playing in slow motion.
  - Hand off the drag velocity on release.
  - Enter and exit along the same path. Panels open downward from the nav rail and close back up it.
  - **Glass** (blur and translucency) only for chrome that floats over the art: the nav rail, the name tag, the home chips and session card, the platform switch, the window controls and toasts. **Opaque** for content: panels, their groups, and sheets. Never glass on glass.
  - Scroll-edge fade instead of dividers.
  - The system font for interface text.
- **hallmark Floor** (`.claude/skills/hallmark/SKILL.md`, "The Floor") governs the CSS hygiene: every colour and font through a token at `:root`, never `transition: all`, animate only `transform` and `opacity`, `overflow-x: clip` on `html` and `body`, `:focus-visible` on every interactive element, a `prefers-reduced-motion` fallback for every animation, no invented metrics, no tracked-capital labels or eyebrows, no middle-dot meta strings, no emoji icons, no card inside a card.
- **Review passes:** `better-accessibility`, `better-layout`, `better-typography`, `better-colors`, `better-ui`, `better-motion` and `better-writing` (project `.claude/skills/`) at the end of each UI phase; `interface-review` on each UI diff.
- `ui-ux-pro-max` is a reference for accessibility and interaction rules (contrast 4.5:1, targets 44 px for touch on Android, visible labels). `design-taste-frontend` targets marketing websites and does not govern this app.

### 4.3 Tokens
Copy the `:root` and `:root[data-theme="light"]` blocks of the concept verbatim into `app/design/tokens.css`.
- **Dark is the default** and the home screen always shows the art. The appearance setting (Dark, Light, System) changes panels and glass only.
- **The palette is sampled from the game's atlases:**
  - teal stone buttons for primary actions and the selected nav item (`--teal-top`, `--teal-bottom`, each with a `--stone` rim);
  - rust for destructive actions (`--rust-*`);
  - gold hairlines along the top edge of panels and sheets (`--gold`);
  - warm dark browns for panel surfaces.
- **Segmented controls** have equal-width segments with one sliding thumb.
- **Accessibility:** honour `prefers-reduced-motion`, `prefers-reduced-transparency` and `prefers-contrast` exactly as the concept does.

### 4.4 Game art and fonts
- **`launcher/concept/extract_art.py` writes the art into `launcher/concept/assets/`.** That folder is gitignored, because it is publisher material taken from the user's own copy of the game.
  - **Key art:** `splash_screen_w_o_logo`, 2880 × 1440, plus a pre-blurred, dimmed copy for the panel screens. Panels crossfade between the two images. Never animate `filter: blur` on the full-size image.
  - **Play button:** the teal stone button from `MainMenuAtlas`.
  - **Close button:** the teal close button from `CommonScreenAtlas`.
  - **Portraits:** three hero portraits used as profile avatars, and the warrior portrait as the Home mark.
  - **Font:** `Lithos`, read straight from `epic_Data` with UnityPy.
- **Lithos is for display only:** the game title, Play, panel titles and the Health score. It is an all-caps face, so never add tracking to it. Myriad ships in only one weight, so interface text stays on the system font.
- **The real app bundles nothing from the game.** On first run it runs the same extraction, through the core CLI, from the detected install into the data folder (§7.6).
- **Everything degrades cleanly when the art is missing:** a gradient replaces the art, a CSS teal button replaces the Play sprite, an SVG glyph replaces the close sprite, and system fonts replace Lithos. Test it with the folder removed.
- **The home art is the AI-upscaled export (`_TextureUpscale/upscaled_png`) scaled down,** because the original is 2048 px wide. [DEFAULT]: use the upscaled copy when it exists, otherwise the original.

## 5. Screens and features

**Frame.** The window is frameless. The top bar is the drag region (`data-tauri-drag-region`). It holds:
- **Top left:** the nav rail, a glass capsule of icon buttons.
- **Top right:** the concept tag (concept only), the **platform switch** (Windows, Android: glass, equal segments, icons only below 900 px) and the minimize and close controls.

**Nav rail.** The order is fixed:
1. Home (the hero portrait);
2. Game files, Saves, Mods, Gameplay and graphics;
3. a separator;
4. Tools, Health, Logs, Settings.

How it behaves:
- Every icon has an `aria-label`.
- A teal stone disc marks the selected icon and springs sideways to the new one.
- One glass **name tag** under the rail follows the hovered or keyboard-focused icon and rests under the selected one, Home included.
- Mods shows its enabled count as a rust badge.

**Panels.** Every screen except Home opens as one opaque panel. It is anchored under the rail and opens downward from it, while the art crossfades to its blurred copy. Its header holds the panel title in Lithos and the game's close button. Escape or close returns to Home along the same path.

### 5.1 Home and Play
- **Full-bleed key art** with a dark vignette at the bottom left, so the text there passes contrast.
- **Bottom left:**
  - the title lockup: "Elements" in gold above "Epic Heroes" in Lithos;
  - one status sentence;
  - **Play**, the game's teal stone button with a Lithos label;
  - a glass round **Launch options** button that opens §5.5;
  - three glass chips: offline patch, profile (with its portrait) and mode. Each chip opens its screen.
- **Bottom right**, hidden below 1100 px: a glass "Since last time" card with the latest ledger results that concern this install (§7.5) and a link to Health. Home shows only real data: no news feed, no currency and no invented numbers.
- **Play flow:** check patch state (§7.4); refuse to launch if the patch is broken or files changed since the last verify, with one button to repair. Back up the active profile's save (§7.6). Write the recovery sentinel. Apply the profile's mods (§5.4) and write its flag set (§7.7). Start `epic.exe` with the display arguments; dismiss the Unity configuration dialog the way `restoration/tools/eeh/game.py` does. On Home the Play cluster becomes a glass session card (live timer, "The launcher comes back when the game closes", Force quit). When the process exits: remove the sentinel, bring the launcher to the front, show a one-line summary. Force quit asks first (sheet) and leaves the pre-session backup in Saves.
- **Android selected:** the Home cluster shows "Waiting for the Android build" with "Choose APK file". Until §11 phase 9 exists, choosing a file only records its path and SHA-256 and says the pipeline is not built yet.

### 5.2 Game files
- Detect the install: the folder containing `epic.exe` and `epic_Data/`. Search order [DEFAULT]: last used path, the Steam library folders from `libraryfolders.vdf`, then ask with a folder picker. Show engine version read from the data files.
- **Check files:** hash every file against the baseline manifest; expected differences are exactly the files the patch and enabled mods own. Show progress and a plain result. Say in the UI that this detects changes made since the restoration started; a check against the pristine game needs Steam's own "Verify integrity" or the depot, and the launcher offers that only as a link.
- **Offline patch:** state (§7.4), patch counts from the patcher report, short hashes. Actions: **Verify** (re-patch into a temp folder from `Assembly-CSharp.dll.orig` and compare bytes), **Repair** (backup, then re-apply), **Remove patch** (sheet; restores the original DLL and removes the helper; saves, mods and backups stay).
- **Roll back:** list of deploy backups (`live_<timestamp>`), newest first, each with Roll back (sheet). Rolling back is itself backed up so it can be undone.

### 5.3 Saves
- **Profiles:** a profile = one save slot + one mod set with order + one flag set + display options (§7.3). Create, rename, duplicate, delete (delete keeps a final backup; [ASK] whether delete is allowed at all in v1). Switching profile swaps the live save via the same export/import as SaveGuard.
- **Back up now, Reset save** (sheet; always backs up first, game boots as a first launch), **Backups** list with Restore (sheet; current save backed up first).
- **Crash recovery:** if the sentinel exists at launcher start, the last session did not end normally: show the warning note from the concept with Keep current / Restore backup. Never restore silently.
- **Save integrity:** latest ledger rows for `save.restart.*`, `save.kill`, `save.reset`.

### 5.4 Mods
- **Installed:** list in load order, drag to reorder (pointer capture, grab offset kept, neighbours spring aside, release continues at the pointer's velocity), arrow keys on the grip as the keyboard alternative. Each row: name, kind, declared platforms, conflict badge ("Overrides X") and missing-dependency badge, enable switch. Enabled state and order are per profile.
- **Install from ZIP:** drop zone or file picker. Validate `eeh-mod.json` (§7.2), unpack into the mod store (§7.6), never into the game folder. New mods start disabled.
- **Apply:** at Play time the enabled mods are applied in order into a staging overlay, then deployed with a backup of every game file they replace; when the game closes nothing is reverted unless the user disables the mod ([DEFAULT]; alternative "apply only for the session" is [ASK]).
- **Browse:** community repositories (§7.3 index format). Contacted only on Refresh or when the tab opens; Settings has the automatic check off by default. Install from a repository = download the ZIP, verify its SHA-256 from the index, then the ZIP path above. Every download is shown with source and size before it starts.

### 5.5 Gameplay and graphics
- **Mode:** Faithful restoration (the game as shipped, only made to work offline) or Custom.
- **Gameplay changes** and **Comfort** lists come from `patch_classes.json` (classes `gameplay_modification` and `qol`). Today these patches are baked in (`toggle: false`), so they show as "Locked on" exactly as in the concept, with the ISS-005 note. When §11 phase 5 lands they become real switches and Faithful mode turns every gameplay modification off.
- **Graphics:** ReShade on/off (rename `d3d9.dll` to `d3d9.dll.eeh-disabled` and back, the method the harness uses), resolution and window mode as launch arguments, texture packs via Mods.

### 5.6 Tools
- **Extract game assets:** textures, audio, models, text into a chosen folder, read-only on the game files. [DEFAULT] engine: UnityPy (already used by the project for BuildSettings) behind the core CLI.
- **Unity and SDKs:** status of the Unity 4.6.3f1 editor, Java + Android SDK, apktool. "Set up" opens the vendor's page or a guide; the launcher never downloads or installs these silently.

### 5.7 Health
Score and per-category bars from `restoration/data/benchmark_latest.json`, the sentence "Only features whose latest automated test passed count", and open issues from `restoration/data/issues.json`. Read-only.

### 5.8 Logs
Sources: Game (`epic_Data/output_log.txt`), Launcher (its own log, §9), Patcher (last report). Filter with highlight, copy, open folder.

### 5.9 Settings
Appearance (Dark by default, Light, System; panels only), return to launcher when the game closes (on), backups to keep (30; pruning only after a newer backup is verified), automatic repository check (off), game folder, data folder.

## 6. Safety rules (non-negotiable)

1. Never modify `Assembly-CSharp.dll.orig` or any baseline file. The original is the source of every patch.
2. Every write to the game folder or the save is preceded by a backup the user can restore from the UI.
3. No permanent deletion of a save without a final backup; Reset is always undoable.
4. Never touch the save while `epic.exe` runs; refuse and say why.
5. Crash safety: the sentinel (§7.6) is written before any multi-step operation and removed after; on start, a leftover sentinel triggers the recovery note (§5.3).
6. Network: none, except an explicit repository refresh or a download the user started. The game itself stays blocked by NetGuard.
7. Never close Steam or any process other than the game the launcher started (and only after asking).
8. The faithful restoration must stay playable with zero mods and zero optional modifications.
9. Never report a feature as working without evidence; launcher self-tests write to the same ledger (§12).

## 7. Contracts (rules, not prose)

### 7.1 Core CLI protocol
The UI never touches files, the registry or processes. It runs `eeh-core <command> [--json-args <json>]` and reads JSON lines from stdout:
```
{"type":"progress","step":"hashing","done":12,"total":156}
{"type":"log","level":"info|warn|error","text":"..."}
{"type":"result","ok":true,"data":{...}}            exactly one, last
{"type":"result","ok":false,"error":{"code":"GAME_RUNNING","message":"plain sentence"}}
```
Exit code 0 when the result is ok, 1 otherwise. Commands: `detect`, `check-files`, `patch-state`, `verify`, `repair`, `remove-patch`, `rollback`, `list-backups`, `save-backup`, `save-restore`, `save-reset`, `profile-*`, `mod-validate`, `mod-install`, `mod-apply`, `repo-refresh`, `play` (streams `{"type":"session","state":"starting|running|exited","exitCode":n}`), `recover`, `extract`, `sdk-status`, `health`. Error codes are an enum in one file (§8).

### 7.2 Mod manifest `eeh-mod.json`
```
id          reverse-dns, [a-z0-9.-]+, unique              required
name        string                                          required
version     semver                                          required
game        semver range of the restoration build            required
platforms   subset of ["windows","android"], non-empty       required
kind        "textures" | "assets" | "reshade-preset" | "config" | "il-patch"
class       "optional_enhancement" | "qol" | "gameplay_modification"     (shown in §5.5 terms)
files       [{ "path": "<game-relative, forward slashes, no ..>", "op": "replace" | "add" }]
depends     { "<id>": "<semver range>" }                     optional
conflicts   ["<id>"]                                         optional
sha256      per file, filled by the packer                   required for repository mods
```
Rules: a mod may write only inside the game folder; two enabled mods writing the same path is a conflict shown on the later one, and the later one wins; a declared `conflicts` pair cannot both be enabled; a missing or out-of-range dependency blocks enabling; `il-patch` mods are [ASK] (they need a patcher plug-in API that does not exist yet).

### 7.3 Profile and repository index
Profile `profiles/<id>/profile.json`: `{ "id", "name", "created", "mods": [{"id","enabled"}] (order = load order), "flags": {"<patch name>": bool}, "display": {"width","height","windowed"}, "reshade": bool }`.
Repository index (static JSON over https): `{ "name", "mods": [{ "id", "version", "name", "platforms", "url", "sha256", "size" }] }`.

### 7.4 Patch state machine
`not_found` -> `original` (DLL hash = `Assembly-CSharp.dll.orig`, never the baseline manifest) -> `patched_verified` (DLL = fresh patch of the original) | `patched_outdated` (a different known build) | `modified` (unknown hash) -> repair -> `patched_verified`. `remove-patch` -> `original`. State is recomputed from hashes on every start; never cached as truth.

### 7.5 Ledger rows the UI shows
Read `restoration/data/results.jsonl` (format in `restoration/tools/eeh/ledger.py`); latest row per test wins; tests listed in its `RETIRED` map are ignored.

### 7.6 Launcher data folder
`%LOCALAPPDATA%\EEHRestoration\` [DEFAULT]: `profiles/`, `mods/<id>/<version>/`, `backups/saves/<profile>/<timestamp>/` (same layout as SaveGuard: `save_registry.reg`, `persistent/eeh_local.db`, `had_key.txt`), `backups/game/<timestamp>/`, `session.sentinel`, `launcher.log`.

### 7.7 Flag set (ISS-005)
One patched DLL for everyone; behaviour is switched at runtime, the way `skip_tutorial.flag` already works (the plan recorded in ISS-005). Each `gameplay_modification` and `qol` patch is changed to branch on `EEHOffline.Flags.On("<patch name>")`, defaulting to the original game's behaviour when the flag is absent. The launcher writes the profile's flags to `<game>/eeh_flags.json` before launch: `{ "<patch name>": true|false }`, nothing else. Core offline patches are not switchable. Faithful mode = every gameplay modification false. Unlocking premium heroes needs a decision on how they become obtainable offline [ASK].

## 8. Architecture contract (code-discipline)

The coding phase follows `/code-discipline` in full: written contract, one owner per file, full-word names, the header and the three banners (SETUP, FUNCTIONS, RUN) in every file, short plain functions, a checker, and the navigation kit (`ARCHITECTURE.md`, `AGENTS.md`, `DECISIONS.md`). Load that skill before Phase 0 and run its checker after every change.

Style: **functional core, imperative shell**, in two programs.

| Role | Program | Holds | May import |
|---|---|---|---|
| `shapes` | core (.NET) | records: Install, PatchState, Profile, ModManifest, Backup, ResultLine | nothing |
| `rules` | core | pure decisions: patch state from hashes, load order and conflicts, dependency check, profile to `eeh_flags.json` content (§7.7), manifest validation | shapes |
| `connections` | core | one file per outside thing: file system, registry, process, zip, IlPatcher, http (repository only), UnityPy bridge | shapes |
| `entrances` | core | one file per CLI command group, JSON line output | rules, connections, shapes |
| `screens` | app (Tauri web UI) | one file per screen of §5, markup + style + script for that screen | bridge, design |
| `bridge` | app | the single file that runs `eeh-core` and parses §7.1 | nothing |
| `design` | app | `tokens.css`, the spring function, the sheet and toast | nothing |
| `tests` (relaxed) | both | rule tests with fixtures; one end-to-end smoke per phase | anything |

`forbidden_by_role`: `rules` must not use the clock, randomness, file system, registry, process or network (time and ids are passed in). The Azure scale-ready rules of code-discipline do not apply (single-user desktop app, no server, no shared store); log that in `DECISIONS.md` on day one, together with the [DEFAULT] choices of this document.

**Single owner for save and patch logic [ASK]:** SaveGuard, deploy and verify already exist in Python (§3). Recommended: the core CLI becomes their only owner and `restoration/tools` calls `eeh-core` for backups, resets and deploys, so the test harness exercises the same code the launcher ships. Alternative: keep both and log the duplication with a retirement date. Ask before Phase 3.

## 9. Recommended stack

- **Tauri 2** shell: small native binary, the concept's HTML/CSS ports directly, and it targets Android later.
- **TypeScript with no UI framework** [DEFAULT], Vite for the dev server: the concept is plain DOM code and a framework buys nothing here.
- **.NET 10 core CLI (`eeh-core`)**: the patcher is already .NET + Mono.Cecil, so patching runs in-process with no second patcher.
- **Spring motion:** the concept's own ~20-line spring (§4.2 values); no animation library.
- **Logging:** one plain line per outside call, to `launcher.log` and stderr.

**The one fork worth confirming before scaffolding [ASK]:** Tauri + web UI (recommended) versus a single .NET app with Avalonia (one language, no bridge, but the concept must be re-drawn in XAML and Android support is weaker). Everything else follows from this answer.

## 10. Repository layout

```
launcher/
  BUILD_PROMPT.md            this file
  ARCHITECTURE.md  AGENTS.md  DECISIONS.md  README.md  architecture-rules.json
  concept/                   launcher-concept.html, fill_snapshot.py, extract_art.py (reference, not shipped; assets/ is gitignored)
  core/                      .NET solution: EEHCore.csproj
    shapes/  rules/  connections/  entrances/
  app/                       Tauri project
    src-tauri/               Rust shell (window, single-instance, spawn eeh-core)
    bridge/  design/  screens/
  tests/                     rule tests and per-phase smoke scripts
  tools/check-discipline.mjs the code-discipline checker
```

## 11. Phases (each ends in something you can show)

Do not build everything at once. Finish a phase, run the checker and its tests, report (§13), then continue.

0. **Contract and skeleton.** Files of §8 and §10, checker passing with 0 errors, `eeh-core --version`, a frameless Tauri window with the art layer, the nav rail and the tokens. *Demo:* the window opens, and a panel opens and closes in light and dark.
1. **Read-only inspection.** `detect`, `check-files`, `patch-state`, `extract-art` (§4.4, into the data folder), Game files screen, Logs screen, Home over the real art. *Demo:* the real install is found and checked without writing anything.
2. **Patch lifecycle.** `verify`, `repair`, `remove-patch`, `rollback`, backups list. *Demo:* remove the patch, re-apply it, roll back, verify; the result is byte-identical to `restoration/tools/verify_build.py`'s output.
3. **Saves and profiles.** Backup, restore, reset, profiles, crash recovery (§5.3, §6.5). *Demo:* reset then restore gives an identical save (the same check as `saveload.py reset`).
4. **Play loop.** §5.1 end to end, return to the launcher, Force quit. *Demo:* play, quit in game, the launcher comes back with the summary; kill the game, the recovery note appears on next start.
5. **Runtime flags (required: ISS-005).** `EEHOffline.Flags` plus the patcher changes of §7.7, real switches in §5.5, Faithful mode. *Demo:* a Faithful profile boots with no gameplay modification active, proved by a scenario run (for example replayed-mission exp is x1) recorded in the ledger.
6. **Mods.** Manifest validation, install, order, conflicts, dependencies, per-profile apply with backup, repositories. *Demo:* two texture mods with a shared file show the override and the later one wins in game.
7. **Tools.** Extraction and SDK status. *Demo:* textures extracted to a folder and viewable.
8. **Health and polish.** Health screen, review passes of §4.2, accessibility sweep (keyboard only, screen reader names, reduced motion, high contrast). *Demo:* the whole app driven by keyboard alone.
9. **Android (blocked until the APK exists, ISS-012).** Inspect the APK, compare its assemblies with Windows, plan the same patch for the Android build. [ASK] before starting.

## 12. Testing and evidence

- `rules` code gets unit tests with fixtures (manifests, hash sets, flag sets).
- Each phase adds one smoke script under `launcher/tests/` that drives `eeh-core` against the real install inside a SaveGuard-equivalent backup, and records its result in `restoration/data/results.jsonl` through the ledger format, covering the inventory ids `system:modding.launcher`, `system:modding.mod_manager`, `system:modding.patch_install`, `system:modding.patch_uninstall`, `system:modding.texture_swap`, `system:modding.asset_extract` as they become true.
- "Done" means the app was started and the feature seen working, not only that it compiles. Say plainly what was not run.

## 13. Report at the end of every phase

What was built (files), checker result, tests run and their results, what was deferred and why, every deviation from the concept or from a [DEFAULT], and new open questions. Keep `DECISIONS.md` in step.

## 14. Open questions for the user

1. §9 stack fork (Tauri + web vs Avalonia).
2. §8 single owner of save and patch logic.
3. §5.3 may a profile be deleted in v1?
4. §5.4 apply mods persistently (default) or only for the session?
5. §7.2 support `il-patch` mods (needs a patcher plug-in API)?
6. §4.2 the Dusklight launcher reference: a link or screenshot, so its cues can be compared with the concept.
