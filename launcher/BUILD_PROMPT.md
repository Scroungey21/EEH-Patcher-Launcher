# Build prompt: EEH Restoration launcher

To Claude Code (or any agentic builder): read this whole document before writing any code. It is written to you. Sections are numbered; later sections point back by number. When this document and your instinct disagree, this document wins; when this document is silent, follow §2.

Written 2026-12-05 from the restoration project's state on that date (benchmark 12.15/100, see `restoration/docs/BENCHMARK.md`).

---

## 1. What you are building

A standalone desktop launcher for the offline restoration of *Elements: Epic Heroes* (Unity 4.6.3f1, Windows, 32-bit Direct3D 9; publisher servers are gone). It finds the game, keeps the offline patch healthy, protects saves, manages mods and optional enhancements, and starts the game, coming back to the foreground when the game closes.

- **Users:** one person on one PC, playing alone, offline. No accounts, no telemetry, no servers of ours.
- **Platforms:** Windows first. Android is a second platform shown in the same app (§5.1) whose pipeline starts only once the APK is provided (ISS-012). Linux via Proton is a stretch goal, not a requirement.
- **Non-goals:** no online play, no store, no auto-update of the game, no cloud saves. The launcher never contacts the network except when the user refreshes a mod repository (§5.4, §6.6). (2026-12-13, user: it also contacts reshade.me and GitHub for the optional ReShade add-on, and GitHub for launcher updates, only with the user's switches: an install, update or check the user asked for, and the daily check at start only while its Settings switch is on; with "Install launcher updates automatically" on, that check also downloads a newer launcher release.)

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
| Patch classes | `restoration/data/patch_classes.json` | Class, reason and `toggle` per patch. Since §11 phase 5 the gameplay modifications and comfort patches are runtime switches (§7.7); the launcher's list of switches is the catalogue `Patcher\flags.json`, and this file gives their titles. |
| Baseline | `restoration/backups/baseline_*/game_files_manifest.json` | SHA-256 of the 156 files of the game folder as it was when the restoration started (2026-12-05). Not the pristine Steam install: its `Assembly-CSharp.dll` is an earlier patched build (`722341E5...`) and `mainData` was already altered (ISS-007). The pristine assembly is `Assembly-CSharp.dll.orig` (`B1FE16AB...`). |
| Concept GUI | `launcher/concept/launcher-concept.html` | The literal visual and interaction reference (§4.1). |

Facts you will need: the game exe is `epic.exe`; a first launch shows Unity's "Configuration" dialog (ISS-009); ReShade is installed as `d3d9.dll` next to the exe and can delay quitting (ISS-015); Steam may be running but is never required, and the launcher must never close it.

## 4. Design direction

### 4.1 The concept is the implementation reference
`launcher/concept/launcher-concept.html` is not a mood board. Layout, screen list, wording, tokens, motion values and states are to be reproduced. Any deviation is listed in the phase report with a reason. Its actions are simulated and its numbers are a dated snapshot (`launcher/concept/fill_snapshot.py`); the real app reads live data (§7).

The app is built with Avalonia (§9), so the concept is **redrawn in XAML, not ported**. Its CSS rules translate as follows:

| Concept (web) | App (Avalonia) |
|---|---|
| `:root` custom properties | `Design/Tokens.axaml` resources: `--teal-top` becomes the `TealTop` colour and the `TealTopBrush` brush, and so on for every token |
| `:root[data-theme="light"]` | `ResourceDictionary.ThemeDictionaries` (Dark, Light), switched with `RequestedThemeVariant` |
| `backdrop-filter` glass over the art | `Design/GlassSurface.cs`: draws the pre-blurred art (§4.4) at the element's offset from the art layer, plus a tint and the rim. No live blur. |
| `transform` and `opacity` animation | `RenderTransform` (translate and scale) and `Opacity`, driven by `Design/Spring.cs` on `TopLevel.RequestAnimationFrame` |
| `aria-label` | `AutomationProperties.Name` |
| `:focus-visible` | the `:focus-visible` pseudo-class style on every interactive control |
| `prefers-reduced-motion`, `prefers-reduced-transparency`, `prefers-contrast` | the Windows settings for animation effects, transparency effects and contrast, read once at start and on change (§9) |

### 4.2 Governing skills
- **The look is a game launcher, not a utility** (user direction, 2026-12-05). The model is the HoYoverse and Riot launchers: the home screen is one full-bleed piece of the game's own key art with **Play at the bottom left**. The other screens are **icons at the top left** that show their name when hovered, focused or selected. The materials are Apple's **opaque + glass** pair. The user first named the Dusklight launcher as a reference too, then dropped it (2026-12-05); it plays no part in the design.
- **The game's own visual language comes first** (§4.4): its key art, its Lithos display face, its teal stone buttons and stone rims, its rust buttons, its gold rules and its hero portraits. Invented decoration is avoided.
- **`/apple-design`** governs feel and materials:
  - Respond on pointer-down.
  - Use interruptible, critically damped springs: `damping 1.0, response 0.35 s` by default, and `damping 0.8, response 0.3 s` only after a drag release. Integrate in real elapsed time so a slow frame catches up instead of playing in slow motion.
  - Hand off the drag velocity on release.
  - Enter and exit along the same path. Panels open downward from the nav rail and close back up it.
  - **Glass** (blur and translucency) only for chrome that floats over the art: the nav rail, the name tag, the home chips and session card, the platform switch, the window controls and toasts. **Opaque** for content: panels, their groups, and sheets. Never glass on glass.
  - Scroll-edge fade instead of dividers.
  - The system font for interface text.
- **hallmark Floor** (`.claude/skills/hallmark/SKILL.md`, "The Floor") governs the styling hygiene, translated into XAML terms (§4.1):
  - every colour, brush and font comes from `Design/Tokens.axaml`, with no literal colours in screens;
  - animate only `RenderTransform` and `Opacity`, never `Width`, `Height`, `Margin` or `Effect`;
  - a `:focus-visible` style on every interactive control;
  - a reduced-motion fallback for every animation;
  - no invented metrics, no tracked-capital labels or eyebrows, no middle-dot meta strings, no emoji icons, and no card inside a card.
- **Review passes:** `better-accessibility`, `better-layout`, `better-typography`, `better-colors`, `better-ui`, `better-motion` and `better-writing` (project `.claude/skills/`) at the end of each UI phase; `interface-review` on each UI diff.
- `ui-ux-pro-max` is a reference for accessibility and interaction rules (contrast 4.5:1, targets 44 px for touch on Android, visible labels). `design-taste-frontend` targets marketing websites and does not govern this app.

### 4.3 Tokens
Carry the `:root` and `:root[data-theme="light"]` blocks of the concept over value for value into `Design/Tokens.axaml`, using the naming rule of §4.1. A rule test compares the two token sets so they cannot drift apart.
- **Dark is the default** and the home screen always shows the art. The appearance setting (Dark, Light, System) changes panels and glass only.
- **The palette is sampled from the game's atlases:**
  - teal stone buttons for primary actions and the selected nav item (`--teal-top`, `--teal-bottom`, each with a `--stone` rim);
  - rust for destructive actions (`--rust-*`);
  - gold hairlines along the top edge of panels and sheets (`--gold`);
  - warm dark browns for panel surfaces.
- **Segmented controls** have equal-width segments with one sliding thumb.
- **Accessibility:** honour reduced motion, reduced transparency and increased contrast exactly as the concept does, using the Windows settings mapped in §4.1.

### 4.4 Game art and fonts
- **`launcher/concept/extract_art.py` writes the art into `launcher/concept/assets/`.** That folder is gitignored, because it is publisher material taken from the user's own copy of the game.
  - **Key art:** `splash_screen_w_o_logo`, 2880 × 1440, plus a pre-blurred, dimmed copy for the panel screens. Panels crossfade between the two images. Never animate `filter: blur` on the full-size image.
  - **Play button:** the teal stone button from `MainMenuAtlas`.
  - **Close button:** the teal close button from `CommonScreenAtlas`.
  - **Portraits:** three hero portraits used as profile avatars, and the warrior portrait as the Home mark.
  - **Font:** `Lithos`, read straight from `epic_Data` with the built-in Unity 4 reader.
- **Lithos is for display only:** the game title, Play, panel titles and the Health score. It is an all-caps face, so never add tracking to it. Myriad ships in only one weight, so interface text stays on the system font.
- **The real app bundles nothing from the game, Lithos included** (it is a commercial typeface). On first run it runs the same extraction (`extract-art`, §7.1) from the detected install into the data folder (§7.6).
- **Loading Lithos from the data folder:** Avalonia's documented font route is embedded `avares://` resources, which this app cannot use. [DEFAULT] A small `Design/DataFolderFonts.cs` implements a font collection over the data folder and registers it at start. Spike this in Phase 0. If it cannot be made to work, fall back to the system font and log it in `DECISIONS.md`.
- **Everything degrades cleanly when the art is missing:**
  - a gradient replaces the art;
  - a vector teal button replaces the Play sprite;
  - a path glyph replaces the close sprite;
  - the system font replaces Lithos.

  Test it with the folder removed.
- **The home art is the AI-upscaled export (`_TextureUpscale/upscaled_png`) scaled down,** because the original is 2048 px wide. [DEFAULT]: use the upscaled copy when it exists, otherwise the original.

## 5. Screens and features

**Frame.** The window is frameless: `ExtendClientAreaToDecorationsHint`, with no system chrome. Pressing on empty top-bar space calls `BeginMoveDrag`, and double-clicking it maximizes. The top bar holds:
- **Top left:** the nav rail, a glass capsule of icon buttons.
- **Top right:** the concept tag (concept only), the **platform switch** (Windows, Android: glass, equal segments, icons only below 900 px) and the minimize and close controls.

**Nav rail.** The order is fixed:
1. Home (the hero portrait);
2. Game files, Saves, Mods, Gameplay and graphics;
3. a separator;
4. Tools, Health, Logs, Settings.

How it behaves:
- Every icon has an `AutomationProperties.Name`, and the name tag shows that same text.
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
- **Android import (§11 phase 9a; user, 2026-12-07).** "Choose APK file" becomes **Add the Android build**, a sheet with five sources. Every source ends in the same imported build (§5.1.1); the launcher never changes the source files.
  1. **APK file** (`.apk`). The OBB is then looked for next to it (source 4); if none is found the sheet asks for it.
  2. **XAPK file** (`.xapk`, a ZIP holding the APK, optional split APKs `config.*.apk`, `manifest.json` and `Android/obb/<package>/*.obb`). Read `manifest.json` for package, version and the `expansions` list; extract only the listed files.
  3. **Separate files:** one APK plus one or two OBB files (`main.` and optionally `patch.`), picked together.
  4. **Folder:** scan one folder (not recursively beyond `Android/obb/<package>/`) for APKs and OBBs and pair them by package name and version code.
  5. **Phone over USB (adb):** list devices with `adb devices`; for `com.gamevil.elements` run `adb shell pm path` and `adb pull` every APK it lists (base and splits), then pull `/sdcard/Android/obb/com.gamevil.elements/`. Needs `adb.exe` (Android platform-tools): found on `PATH` first (this PC has one from scrcpy), else the user points to it, else Tools reports it missing (§5.6); the launcher never downloads it. Only reads from the phone. [DEFAULT] whether the OBB folder is readable over adb on the user's Android version is checked on the real phone; if it is not, the sheet says so and asks for the OBB another way. The phone's save data (`/data/data/…`) is out of scope (needs root).

#### 5.1.1 The imported build
- Stored under `%LOCALAPPDATA%\EEHRestoration\android\<versionCode>\` (base APK, splits, OBBs) with `build.json`: package, version name, version code, source kind, and SHA-256 and size of every file. Never inside the repository, never committed (publisher content).
- Checks, each shown in plain words: package is `com.gamevil.elements`; the OBB name is `main.<versionCode>.<package>.obb` and matches the APK's version code (a mismatch warns, does not block); a missing main OBB warns that the game cannot load its data; split APKs are kept together with the base. The version code of a bare APK is read from its binary `AndroidManifest.xml` in Rules [DEFAULT].
- Adding the same version again (same hashes) changes nothing; a different file for the same version code asks before replacing.
- Reference build (user, 2026-12-07): `Elements_+Epic+Heroes_1.6.7_APKPure.xapk`, version 1.6.7, version code 914, SHA-256 `FD0B199D…6954F62`, holds `com.gamevil.elements.apk` and `main.914.com.gamevil.elements.obb` (a ZIP). The APK is a **Mono** build (`assets/bin/Data/Managed/Assembly-CSharp.dll`, `libmono.so`, armeabi-v7a and x86), so the Windows IL patch approach can carry over.

### 5.2 Game files
- Detect the install: the folder containing `epic.exe` and `epic_Data/`. Search order [DEFAULT]: last used path, the Steam library folders from `libraryfolders.vdf`, then ask with a folder picker. Show engine version read from the data files.
- **Check files:** hash every file against the baseline manifest; expected differences are exactly the files the patch and enabled mods own. Show progress and a plain result. Say in the UI that this detects changes made since the restoration started; a check against the pristine game needs Steam's own "Verify integrity" or the depot, and the launcher offers that only as a link.
- **Offline patch:** state (§7.4), patch counts from the patcher report, short hashes. Actions: **Verify** (re-patch into a temp folder from `Assembly-CSharp.dll.orig` and compare bytes), **Repair** (backup, then re-apply), **Remove patch** (sheet; restores the original DLL and removes the helper; saves, mods and backups stay).
- **Roll back:** list of deploy backups (`live_<timestamp>`), newest first, each with Roll back (sheet). Rolling back is itself backed up so it can be undone.

### 5.3 Saves
- **Profiles:** a profile = one save slot + one mod set with order + one flag set + display options (§7.3). Create, rename, duplicate, delete. Switching profile swaps the live save via the same export/import as SaveGuard.
- **Delete is in v1, always with a final backup** (decided by the user, 2026-12-05). The rules:
  - **Who can be deleted.** Not the active profile: its Delete button is disabled and says "Switch to another profile first". Never the last remaining profile. Never while `epic.exe` runs (§6.4).
  - **Confirmation.** A sheet that names the profile, with the rust destructive button "Delete profile". It explains that a final backup is kept and the profile can be brought back.
  - **The final backup.** Written to `backups/deleted-profiles/<profile id>/<timestamp>/` (§7.6): the profile's save, in the SaveGuard layout, plus its `profile.json` (mod order, enabled states, flags, display). The backup is read back and its hashes checked **before** anything is removed. If that check fails, nothing is deleted and the error is shown.
  - **What stays.** Installed mod files are shared and stay in the mod store.
  - **Bringing it back.** A "Deleted profiles" list in Saves, shown only when non-empty, offers **Restore** on each entry. Restore recreates the profile under its old name (with " (restored)" appended if the name is taken). It does not make it active.
  - **No automatic pruning.** Final backups are never removed by the "backups to keep" setting. Removing one is a separate permanent deletion, behind its own sheet that says it cannot be undone.
  - **Actions:** `profile-delete` and `profile-restore` (§7.1). Rule tests cover the guards: the active profile, the last profile, the game running, and a failed backup check.
- **Back up now, Reset save** (sheet; always backs up first, game boots as a first launch), **Backups** list with Restore (sheet; current save backed up first).
- **Crash recovery:** if the sentinel exists at launcher start, the last session did not end normally: show the warning note from the concept with Keep current / Restore backup. Never restore silently.
- **Save integrity:** latest ledger rows for `save.restart.*`, `save.kill`, `save.reset`.

### 5.4 Mods
- **Installed:** list in load order, drag to reorder (pointer capture, grab offset kept, neighbours spring aside, release continues at the pointer's velocity), arrow keys on the grip as the keyboard alternative. Each row: name, kind, declared platforms, conflict badge ("Overrides X") and missing-dependency badge, enable switch. Enabled state and order are per profile.
- **Install from ZIP:** drop zone or file picker. Validate `eeh-mod.json` (§7.2), unpack into the mod store (§7.6), never into the game folder. New mods start disabled.
- **Apply: mods stay applied** (decided by the user, 2026-12-05). The enabled mods are applied in load order into a staging overlay, then deployed into the game folder with a backup of every game file they replace. Nothing is reverted when the game closes.
  - **One record of what is deployed:** `mods/deployed.json` (§7.6) lists every game file the mods currently own, which mod and version owns it, its deployed hash, and where the replaced original is backed up. Check files (§5.2) treats exactly these files, plus the patch's own files, as expected differences.
  - **Reconcile, never patch over.** Before each Play, the deployed state is compared with the active profile's enabled mods and order. Files whose owner changed are redeployed, files no longer owned are restored from their backups, and new files are deployed. The same reconcile runs from **Apply now** in Mods. A profile switch only marks the state stale; the reconcile happens at the next Play or Apply now.
  - **Zero mods means the faithful game files** (§6.8). A reconcile with no enabled mods leaves every file the mods touched as it was before them, checked by hash.
  - **Remove patch** (§5.2) also offers to revert all mods first, in the same confirmation sheet.
  - **Damaged deployments:** if a deployed file's hash no longer matches `deployed.json` (changed outside the launcher), Mods shows it and the reconcile stops for that file until the user chooses Redeploy or Keep.
  - **Play stops on a damaged file** (user, 2026-12-12): Play refuses before writing anything while a deployed file is damaged, with MOD_DAMAGED "<path> was changed outside the launcher. Open Mods to redeploy it or keep it."
- **Browse:** community repositories (§7.3 index format). Contacted only on Refresh or when the tab opens; Settings has the automatic check off by default. Install from a repository = download the ZIP, verify its SHA-256 from the index, then the ZIP path above. Every download is shown with source and size before it starts.

### 5.5 Gameplay and graphics
- **Mode:** Faithful restoration (the game as shipped, only made to work offline) or Custom.
- **Gameplay changes** and **Comfort** lists come from `patch_classes.json` (classes `gameplay_modification` and `qol`). Since §11 phase 5 they are real switches (§7.7) while the patch can switch (patched and verified by this launcher; otherwise they show "Locked on" with the reason, Repair); Faithful mode turns every gameplay modification off and leaves the comfort switches as they are. A bundled "Faithful" profile (every switch off, a save of its own) is seeded once at the app's first start after adoption; "Main" keeps every change on. Faithful is still not the exact original in the ways §7.7 lists.
- **Faithful means none** (user, 2026-12-12): Faithful also requires that no mod of class `gameplay_modification` is enabled. Choosing Faithful switches such mods off in the profile; enabling one makes the profile Custom.
- **Graphics:** ReShade on/off (rename `d3d9.dll` to `d3d9.dll.eeh-disabled` and back, the method the harness uses), resolution and window mode as launch arguments, texture packs via Mods.
- **ReShade is optional** (user, 2026-12-13): a separate add-on that changes how the game looks, never part of the restoration; new profiles and Faithful have no `reshade` wish (null, fix stage 2026-12-13), so Play leaves the folder's ReShade as found until the user switches it. With none installed an "Install ReShade (optional)" row replaces the switch: after a sheet naming the sources, the approximate size, "not affiliated with ReShade" and that ReShade publishes no list of file fingerprints, the launcher downloads the official setup from reshade.me (ReShade32.dll from its appended ZIP becomes `d3d9.dll`) and the standard shaders from crosire/reshade-shaders (slim branch), writes a minimal `ReShade.ini` and records every file it wrote with its SHA-256. Only that install is updated (a check at most once a day at start behind a Settings switch, on by default, then "ReShade x.y.z is available" with Update) and removed (only unchanged files). A ReShade the user installed shows as "installed by you" and is changed only by "Let the launcher manage ReShade", which backs their files up first. Never while the game runs. CLI: reshade-status, reshade-install, reshade-update, reshade-adopt, reshade-remove.

### 5.6 Tools
- **Extract game assets:** textures (PNG), audio, models (OBJ), text and fonts into a chosen folder. The built-in .NET reader handles Unity 4 serialized format 9 and reads the game files without writing to them. The viewer filters extracted textures and previews the selection.
- **Unity and SDKs:** status of the Unity 4.6.3f1 editor, Java + Android SDK, Android platform-tools (`adb`, for §5.1 source 5), apktool. "Set up" opens the vendor's page or a guide; the launcher never downloads or installs these silently.

- **Extraction CLI:** `extract` accepts a game `path`, an absolute `output` folder, optional `kinds` and `sources`, and an `existing` policy (`skip` by default, or `replace` for files whose current hash matches the manifest). Send `cancel` on standard input to stop while keeping completed files. The output manifest is `eeh-extract.json`.

### 5.7 Health
The Health screen and `eeh-core health [--json-args {"path":"<install>"}]` read `restoration/data/benchmark_latest.json`, `benchmark_latest.android.json` and `issues.json` from the selected install. Health displays each platform’s score, dated coverage, category bars and issue summaries. It flags test ledger updates newer than the local benchmark. Absent and invalid local files are shown independently. Health also includes public project benchmark summaries in `publishedBenchmark` and `publishedAndroidBenchmark`. Without local evidence, including without a Windows install, the screen shows the corresponding published project snapshot and its date. Health opens and refreshes the report read-only.

### 5.8 Logs
Sources: Game (`epic_Data/output_log.txt`), Launcher (its own log, §9), Patcher (last report). Filter with highlight, copy, open folder.

### 5.9 Settings
Appearance (Dark by default, Light, System; panels only), return to launcher when the game closes (on), backups to keep (30; pruning only after a newer backup is verified), automatic repository check (off), game folder, data folder. (2026-12-13, user: check for ReShade updates (on) and check for launcher updates (on): once a day at start from this project's GitHub Releases, with Check now, "Launcher <version> is available" on Home and Settings, Download and restart (SHA-256 checked against the release's SHA256SUMS.txt, swapped on restart, rolled back on failure, never while the game runs) and Go back to the previous version once; a folder that cannot be written opens the release page instead. Fix stage, 2026-12-13: "Install launcher updates automatically" (on): the daily check also downloads a newer release, checks it against SHA256SUMS.txt and installs it when the user closes the launcher; the swap stages each file and renames it into place with the two programs last, and an interrupted swap is put back by the release's updater at the next start. ReShade updates are never downloaded on their own: its check only reports.)

## 6. Safety rules (non-negotiable)

1. Never modify `Assembly-CSharp.dll.orig` or any baseline file. The original is the source of every patch.
2. Every write to the game folder or the save is preceded by a backup the user can restore from the UI.
3. No permanent deletion of a save without a final backup; Reset is always undoable.
4. Never touch the save while `epic.exe` runs; refuse and say why.
5. Crash safety: the sentinel (§7.6) is written before any multi-step operation and removed after; on start, a leftover sentinel triggers the recovery note (§5.3).
6. Network: none, except an explicit repository refresh or a download the user started. The game itself stays blocked by NetGuard. (2026-12-13: also the optional ReShade add-on's check and downloads, §5.5, and the launcher's own update check and download from this project's GitHub Releases, §5.9, through the same connection and address rules; no token, User-Agent `EEH-Launcher/<version>`.)
7. Never close Steam or any process other than the game the launcher started (and only after asking).
8. The faithful restoration must stay playable with zero mods and zero optional modifications.
9. Never report a feature as working without evidence; launcher self-tests write to the same ledger (§12).

## 7. Contracts (rules, not prose)

### 7.1 Actions and the core CLI protocol
Every operation is one **action**: a method in `Actions/`, the only code allowed to combine rules and connections (§8). Screens never touch files, the registry or processes. They call actions in-process and receive progress through `IProgress<ProgressLine>`, plus one final `ActionResult`.

The same actions are also exposed as a console program, so the Python harness in `restoration/tools`, the smoke tests and the user can drive them without the UI. It runs as `eeh-core <command> [--json-args <json>]` and writes the same progress and result shapes as JSON lines on stdout:
```
{"type":"progress","step":"hashing","done":12,"total":156}
{"type":"log","level":"info|warn|error","text":"..."}
{"type":"result","ok":true,"data":{...}}            exactly one, last
{"type":"result","ok":false,"error":{"code":"GAME_RUNNING","message":"plain sentence"}}
```
Exit code 0 when the result is ok, 1 otherwise. Commands, one per action:
- `detect`, `check-files`, `patch-state`, `verify`, `repair`, `remove-patch`, `rollback`, `list-backups`;
- `save-backup`, `save-restore`, `save-reset`, `profile-*`;
- `mod-validate`, `mod-install`, `mod-apply`, `repo-refresh`;
- `play`, which streams `{"type":"session","state":"starting|running|exited","exitCode":n}`;
- `recover`, `extract`, `extract-art`, `sdk-status`, `health`.

Error codes are an enum in one file in `Shapes/` (§8). The UI and the CLI must never disagree: a CLI command is a thin wrapper over its action, with no logic of its own.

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
`%LOCALAPPDATA%\EEHRestoration\` [DEFAULT]: `profiles/`, `mods/<id>/<version>/`, `mods/deployed.json` (§5.4), `backups/saves/<profile>/<timestamp>/` (same layout as SaveGuard: `save_registry.reg`, `persistent/eeh_local.db`, `had_key.txt`), `backups/deleted-profiles/<profile id>/<timestamp>/` (§5.3, never pruned automatically), `backups/game/<timestamp>/`, `session.sentinel`, `launcher.log`.

### 7.7 Flag set (ISS-005)
One patched DLL for everyone; behaviour is switched at runtime, the way `skip_tutorial.flag` already works (the plan recorded in ISS-005). Each `gameplay_modification` and `qol` patch is changed to branch on `EEHOffline.Flags.On("<key>")`, defaulting to the original game's behaviour when the flag is absent, not a bool, or the file is absent or malformed. The keys are the patch names, with three departures the user chose on 2026-12-07: the two former hidden core changes are switches under their helper names, `GrantAreaClearPotions` (+5 flasks of each kind per cleared area) and `SwapResourcesForPackage` (the gold and gem exchange in the resource shop), and the two raid-intro entries share one key, `Patch_RaidIntroDelay_Halve`. The catalogue of keys is written by the patcher at build (`Patcher\flags.json`); the launcher never invents a key. Play writes the active profile's flags to `<game>/eeh_flags.json` before launch (`{ "<key>": true|false }` for every key, nothing else) and leaves it after the session; remove-patch deletes it. Core offline patches are not switchable. Faithful mode = every gameplay modification false. Switch-off is the original game except in two listed places: with "All heroes available" off the three unreleased heroes (placeholders in the original, never obtainable) are earned by clearing campaign areas, the Monk at Desert level 14, the Duelist at Swamp level 23 and the Engineer at Winter level 32 (the user's decision); with the exchange off the resource shop shows "Shop unavailable" and buys nothing, because the original body starts a real-money purchase (kept for safety; approved by the user, 2026-12-12). Faithful also keeps what offline play always needed: the Wizard is present from the start, and companions get 30% of the leader's real experience (the restored party fix).

## 8. Architecture contract (code-discipline)

The coding phase follows `/code-discipline` in full: written contract, one owner per file, full-word names, the header and the three banners (SETUP, FUNCTIONS, RUN) in every file, short plain functions, a checker, and the navigation kit (`ARCHITECTURE.md`, `AGENTS.md`, `DECISIONS.md`). Load that skill before Phase 0 and run its checker after every change.

Style: **functional core, imperative shell**, in one .NET solution with three projects (§10): a core library, the Avalonia app and the console CLI. C# conventions from the code-discipline language table apply:
- PascalCase file names;
- one file per owned type;
- role folders in PascalCase, matching the namespaces.

A screen is necessarily two files, `<Name>Screen.axaml` and `<Name>Screen.axaml.cs`. That pair counts as one owner, and the checker treats it so.

| Role | Project | Holds | May import |
|---|---|---|---|
| `Shapes` | core | records: Install, PatchState, Profile, ModManifest, Backup, ProgressLine, ActionResult, ErrorCode | nothing |
| `Rules` | core | pure decisions: patch state from hashes, load order and conflicts, dependency check, profile to `eeh_flags.json` content (§7.7), manifest validation | Shapes |
| `Connections` | core | one file per outside thing: file system, registry, process, zip, IlPatcher, http (repository only), Unity asset files, Skia images, extraction output and SDK metadata | Shapes |
| `Actions` | core | one file per action group of §7.1 (Install, Patch, Saves, Profiles, Mods, Play, Tools, Health); the only place rules and connections meet | Rules, Connections, Shapes |
| `Cli` | cli | the console entrance: argument parsing and JSON-line output for each action | Actions, Shapes |
| `Screens` | app | one screen of §5 per AXAML and code-behind pair: its layout, its interaction and its own state | Actions, Design, Shapes |
| `Design` | app | `Tokens.axaml`, `Spring.cs`, `GlassSurface.cs`, `DataFolderFonts.cs`, and the shared controls: `NavRail`, `NameTag`, `Sheet`, `Toast`, `SegmentedControl`, `Switch` | Shapes |
| `Tests` (relaxed) | tests | rule tests with fixtures, headless UI tests, and one end-to-end smoke per phase | anything |

- **No MVVM framework** [DEFAULT]. Each screen's code-behind owns its interaction, following code-discipline's "a screen's own logic lives in the screen file". Use compiled bindings only where a list needs them. Adopting a framework later is a contract change, logged in `DECISIONS.md`.
- **`forbidden_by_role`:** `Rules` must not use the clock, randomness, file system, registry, process or network; time and ids are passed in. `Screens` must not use `System.IO`, `Microsoft.Win32` or `System.Diagnostics.Process`.
- **Azure rules do not apply.** code-discipline's Azure scale-ready rules are for servers; this is a single-user desktop app with no shared store. Log that in `DECISIONS.md` on day one, together with the [DEFAULT] choices of this document.

**Single owner for save and patch logic (decided by the user, 2026-12-05).** The core actions become the only owner of:
- save backup, restore and reset;
- the crash sentinel;
- deploy and rollback;
- verify and repair.

`restoration/tools` keeps its commands and flags, but calls `eeh-core` for these, so the test harness exercises the same code the launcher ships.

How the move happens:
1. **One connection file on the Python side.** `restoration/tools/eeh/core.py` runs `eeh-core <command>` and parses the §7.1 JSON lines. `saveguard.py`, `deploy.py` and `verify_build.py` call it and nothing else for owned operations. This is the only place Python touches `eeh-core`.
2. **Parity before handover.** Python stays the owner of an operation until the matching action passes a parity test on the same input:
   - the same registry export, compared as sorted UTF-16 lines;
   - the same `eeh_local.db` hash;
   - the same deployed DLL hashes;
   - the same backup layout.

   The result is recorded in the ledger. In the change that switches the Python function to `eeh-core`, its old body is deleted, not kept as a fallback. Neither side may own an operation for longer than its phase.
3. **Old backups stay usable.** The core reads the existing layouts: `restoration/backups/live_*`, SaveGuard run folders, and the baseline snapshot.
4. **Launching the game is not part of this move.** The harness keeps its own runner (`game.py`), because it needs test-only controls (done file, kill on done, scenario files). The Unity configuration-dialog dismissal is then written twice, once in Python and once in C#. Log that as a known duplication in `DECISIONS.md`, and keep both versions checked by the same smoke scenario.

## 9. Stack

**Decided by the user on 2026-12-05: a single .NET app with Avalonia.** This was the one open fork; the earlier recommendation was Tauri with a web UI.
- **What this buys:** one language, no process bridge, and patching runs in the same process as the UI.
- **What it costs:** the concept is redrawn in XAML (§4.1), and glass is simulated with pre-blurred art (§4.4) because there is no in-window backdrop blur.

The pieces:
- **.NET 10 and Avalonia 12** [DEFAULT]: use the current stable 12.x release at scaffold time and pin it in `Directory.Packages.props`. The patcher is already .NET with Mono.Cecil, so the core references `patcher/IlPatcher` code directly; there is no second patcher.
- **No MVVM or UI framework** beyond Avalonia itself (§8).
- **Spring motion:** `Design/Spring.cs`, a port of the concept's spring. It uses the §4.2 values, advances on `TopLevel.RequestAnimationFrame`, integrates real elapsed time in fixed substeps, and writes only `RenderTransform` and `Opacity`. No animation library. Avalonia's keyframe animations and transitions are not used for anything the user can interrupt.
- **System settings** (§4.1):
  - reduced motion: Windows "Animation effects" (`SystemParametersInfo` `SPI_GETCLIENTAREAANIMATION`);
  - reduced transparency: "Transparency effects" (`HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize\EnableTransparency`);
  - contrast: Avalonia's platform colour values (`ContrastPreference`).

  Each is read in one connection file and re-read when the system reports a settings change.
- **Single instance:** a named mutex. A second launch brings the running window forward.
- **Packaging** [DEFAULT]: `dotnet publish -r win-x64 --self-contained -p:PublishSingleFile=true`. No installer in v1. The launcher can be 64-bit even though the game is 32-bit.
  (2026-12-13, user: the end user needs no .NET and no Python. The release is self-contained for win-x64 as one folder, not single-file: `EEH.Launcher.exe` and `eeh-core.exe` share one runtime in that folder, and `Patcher\`, `Patcher\Helper\` stay files on disk; single-file would bundle them away and carry the runtime twice. The shipped IlPatcher stays framework-dependent with unchanged bytes and runs inside `eeh-core patcher-host` on the release's runtime. No VC++ redistributable is needed (the native libraries import only Windows DLLs and the Universal CRT); ReShade's `d3dcompiler_47.dll` ships with Windows 10 and 11. Phase 7 made art and asset extraction self-contained. The release is `EEH-Launcher-v<version>-win-x64.zip` with `SHA256SUMS.txt`, built by `launcher/tools/build_release.py`, §13.)
- **Tests:** xUnit for `Rules`, and `Avalonia.Headless` for screen tests (the rail, name tag, panel open and close, sheet focus, keyboard-only paths).
- **Logging:** one plain line per outside call, to `launcher.log` and to the debug output.
- **Checker:** `tools/check_discipline.py`, dependency-free Python like the rest of `restoration/tools`. It reads C# and AXAML with regular expressions, and its header states that limit.
- **Android:** the launcher itself stays a Windows app. "Android" in §5 means managing the Android build of the game from this PC (ISS-012). Running the launcher on an Android device is not planned [ASK if wanted].
- **Verify in the Phase 0 spike,** because these are the least certain API points:
  - `TopLevel.RequestAnimationFrame` timing;
  - the `ContrastPreference` source;
  - the data-folder font collection (§4.4);
  - `GlassSurface` drawing the blurred art at the element's offset.

  Record the outcome in `DECISIONS.md`.

## 10. Repository layout

```
launcher/
  BUILD_PROMPT.md            this file
  ARCHITECTURE.md  AGENTS.md  DECISIONS.md  README.md  architecture-rules.json
  concept/                   launcher-concept.html, fill_snapshot.py, extract_art.py (reference, not shipped; assets/ is gitignored)
  Launcher.sln  Directory.Packages.props
  Core/                      EEH.Core.csproj (class library, references patcher/IlPatcher sources)
    Shapes/  Rules/  Connections/  Actions/
  Cli/                       EEH.Cli.csproj, assembly name eeh-core (console; thin wrappers over Actions)
  App/                       EEH.Launcher.csproj (Avalonia)
    App.axaml  MainWindow.axaml       (the stage: art layer, top bar, Home, panel host)
    Design/                  Tokens.axaml, Spring.cs, GlassSurface.cs, DataFolderFonts.cs, shared controls
    Screens/                 HomeScreen, GameFilesScreen, SavesScreen, ModsScreen, GameplayScreen,
                             ToolsScreen, HealthScreen, LogsScreen, SettingsScreen (.axaml + .axaml.cs)
  Tests/                     EEH.Tests.csproj (xUnit rules, Avalonia.Headless screens) and per-phase smoke scripts
  tools/check_discipline.py  the code-discipline checker
```

What git tracks (user, 2026-12-13): the root `.gitignore` is a whitelist of what an end user needs, `README.md`, `docs/`, `launcher/` without `Tests/`, `tools/`, `releases/` and `concept/assets/`, `patcher/IlPatcher/IlPatcher.csproj` and `Program.cs`, and `OfflineHelper/`. Tests, checker, `restoration/`, research folders and root scripts stay on disk, untracked. A clean clone builds `launcher/Launcher.Release.slnx` (no tests); `launcher/Launcher.slnx` with the tests is the local development solution.

## 11. Phases (each ends in something you can show)

Do not build everything at once. Finish a phase, run the checker and its tests, report (§13), then continue.

0. **Contract, skeleton and spike.**
   - The files of §8 and §10, with the checker passing at 0 errors.
   - `eeh-core --version`.
   - A frameless Avalonia window with the art layer, the nav rail, the name tag, `Tokens.axaml` and `Spring.cs`.
   - The spike items of §9: glass over the art, Lithos from the data folder, frame timing and the contrast source.

   *Demo:* the window opens and a panel opens and closes in dark and light, with the indicator and name tag springing between icons at the display's frame rate.
1. **Read-only inspection.** `detect`, `check-files`, `patch-state`, `extract-art` (§4.4, into the data folder), Game files screen, Logs screen, Home over the real art. *Demo:* the real install is found and checked without writing anything.
2. **Patch lifecycle.** `verify`, `repair`, `remove-patch`, `rollback`, backups list. *Demo:* remove the patch, re-apply it, roll back, verify; the result is byte-identical to `restoration/tools/verify_build.py`'s output. *Handover (§8):* the patch operations pass parity, then `deploy.py` and `verify_build.py` switch to `eeh-core` and their old bodies are deleted.
3. **Saves and profiles.** Backup, restore, reset, profiles including delete and restore of a deleted profile, crash recovery (§5.3, §6.5). *Demo:* reset then restore gives an identical save (the same check as `saveload.py reset`). *Handover (§8):* the save operations pass parity, `saveguard.py` switches to `eeh-core`, and `python restoration/tools/saveload.py all` passes again on the new owner, recorded in the ledger.
4. **Play loop.** §5.1 end to end, return to the launcher, Force quit. *Demo:* play, quit in game, the launcher comes back with the summary; kill the game, the recovery note appears on next start.
5. **Runtime flags (required: ISS-005).** `EEHOffline.Flags` plus the patcher changes of §7.7, real switches in §5.5, Faithful mode. *Demo:* a Faithful profile boots with no gameplay modification active, proved by a scenario run (for example replayed-mission exp is x1) recorded in the ledger.
6. **Mods.** Manifest validation, install, order, conflicts, dependencies, deploy and reconcile with `deployed.json` and backups, Apply now, repositories. *Demo:* two texture mods with a shared file show the override and the later one wins in game.
7. **Tools.** Extraction and SDK status. *Demo:* textures extracted to a folder and viewable.
8. **Health and polish.** Health screen, review passes of §4.2, accessibility sweep (keyboard only, screen reader names, reduced motion, high contrast). *Demo:* the whole app driven by keyboard alone.
9. **Android (ISS-012: the XAPK was provided 2026-12-07).**
   - **9a. Import.** Built right after phase 4, before phase 5 (user, 2026-12-07). The five sources of §5.1 and the imported build of §5.1.1, with `eeh-core android-import` / `android-list` / `android-devices` and tests on small fixture APK, XAPK and OBB files built by the tests (never the real ones). *Demo:* the reference XAPK, the same build as separate files, and the folder holding them all import to one identical `build.json`; adb is shown with a phone if one is connected, otherwise the missing-adb and no-device states.
   - **9b. Patch.** Inspect the imported APK, compare its assemblies with Windows, plan the same patch for the Android build, re-sign. [ASK] before starting.
10. **il-patch mods (optional, final; user, 2026-12-12).** Code mods through a patcher plug-in API (§7.2 `il-patch`), built only if the user asks for it after phase 9. Until then a manifest with `kind: il-patch` is refused with MOD_UNSUPPORTED, "Code mods are not supported yet."

## 12. Testing and evidence

- `Rules` code gets xUnit tests with fixtures (manifests, hash sets, flag sets, and the token parity of §4.3).
- Screens get `Avalonia.Headless` tests for behaviour the concept defines: nav selection and name tag text, panel open and close with Escape, sheet focus and cancel, segmented controls, and keyboard reorder of mods. Screenshots from headless rendering are evidence for layout only, not for motion.
- Each phase adds one smoke script under `launcher/tests/` that drives `eeh-core` against the real install inside a SaveGuard-equivalent backup, and records its result in `restoration/data/results.jsonl` through the ledger format, covering the inventory ids `system:modding.launcher`, `system:modding.mod_manager`, `system:modding.patch_install`, `system:modding.patch_uninstall`, `system:modding.texture_swap`, `system:modding.asset_extract` as they become true.
- "Done" means the app was started and the feature seen working, not only that it compiles. Say plainly what was not run.

## 13. Report at the end of every phase

What was built (files), checker result, tests run and their results, what was deferred and why, every deviation from the concept or from a [DEFAULT], and new open questions. Keep `DECISIONS.md` in step.

**Version and test build at every stop (user, 2026-12-08).**
- Version syntax `<full version>.<major stable update>.<minor update><bugfix>`. The bugfix is a letter after the minor number (`0.0.2a`) [DEFAULT, confirm]. Phases 0-4 and 9a are `v0.0.1`. Each later phase adds one minor update (`0.0.2`, `0.0.3`, …), fixes between phases add a bugfix letter, and finishing every phase of §11 makes `v0.1.0`.
- The version lives in one place, `launcher/Directory.Build.props` (`<Version>`), and is stamped on `EEH.Launcher.exe` and `eeh-core.exe`. (2026-12-13: `<LauncherVersion>` holds the user's syntax, for example `0.0.3a`, and becomes the InformationalVersion the launcher shows and compares; `<Version>` is its numeric twin with the bugfix letter as a fourth number (`0.0.3.1`), because .NET's AssemblyVersion and FileVersion take numbers only. Never pass `-p:Version` on the command line.)
- At the end of every phase (after the commit), publish the app and the CLI from the committed sources (from the repository itself with a clean working tree, not an exported copy: the build embeds its source path, so a copy elsewhere ships an `EEHOffline.dll` whose hash differs from the deployed helper and the install reads as outdated), Release, `win-x64`, framework-dependent, into `launcher/releases/EEH-Launcher-v<version>/` (git-ignored), start it once to check it opens, and give the user the path.
- (2026-12-13, user: from now on the test build is the self-contained release ZIP instead of the framework-dependent folder.) Build it with `python -B launcher/tools/build_release.py --output launcher/releases/v<version>` from the clean repository: it publishes `launcher/App/EEH.Launcher.csproj` and `launcher/Cli/EEH.Cli.csproj` with `dotnet publish -c Release -r win-x64 --self-contained true -o <folder>` into one folder, deletes the `*.pdb` files, writes `eeh-launcher-files.json`, packs `EEH-Launcher-v<version>-win-x64.zip` (forward-slash names, never Compress-Archive) and writes `SHA256SUMS.txt`. Check the ZIP with `EEH_RELEASE_ZIP=<zip> dotnet test launcher/Launcher.slnx --no-build --filter LauncherReleaseZipTests`, check that `Patcher\IlPatcher.dll` and `Patcher\Helper\EEHOffline.dll` in the folder hash the same as the dev build, and that `eeh-core.exe patch-state` run from the folder reads the real install as before. A GitHub release (tag `v<version>`, assets the ZIP and SHA256SUMS.txt, not a draft or prerelease) is what the launcher's update check finds; publishing one is the user's step.

## 14. Open questions for the user

Resolved (user, 2026-12-05): the §9 stack is a .NET app with Avalonia, the core is the single owner of save and patch logic (§8), profiles can be deleted in v1 with a final backup (§5.3), and mods stay applied until switched off (§5.4).

1. §7.2 support `il-patch` mods (needs a patcher plug-in API)? **Deferred by the user (2026-12-12):** refused for now with MOD_UNSUPPORTED; the optional final phase 10 of §11.
2. §9 should the launcher itself ever run on an Android device?
