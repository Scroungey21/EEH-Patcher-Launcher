# Issue tracker (generated from data/issues.json)

| ID | Sev | State | Area | Title |
|---|---|---|---|---|
| ISS-001 | high | open | security | Plaintext API key in re-agent.yaml (root and eeh-unity/) |
| ISS-002 | high | open | distribution | Shipped _EEH_Patch package is stale vs the live/working build |
| ISS-004 | medium | open | offline | UnlockTheDungeon server op has no local handler |
| ISS-006 | medium | open | test-env | ReShade (d3d9.dll) injects into every run and reports effect compile errors |
| ISS-011 | medium | open | docs | Existing docs are stale or inaccurate |
| ISS-012 | medium | open | android | Android version not yet provided |
| ISS-013 | medium | open | testing | Gameplay coverage needs an in-process test driver |
| ISS-015 | medium | open | enhancement | Quit hangs while ReShade is still compiling effects |
| ISS-018 | medium | open | patch | Inventory persist appended to AccountState.AddGeneratedItems never runs |
| ISS-003 | low | open | patch | Patch_Connection_ShowReconnectAlert is a no-op |
| ISS-007 | low | open | preservation | mainData modified in place by _DepthFix/qualitypatch.py |
| ISS-009 | low | open | ux | Unity 'Configuration' dialog blocks first launch |
| ISS-010 | low | open | patch | Diagnostic trace logging ships in the release assembly |
| ISS-016 | low | open | restoration | Hero.OnDestroy NullReferenceException during application shutdown (original game bug) |
| ISS-017 | low | open | fidelity | Faithful mode still differs from the original game in four known ways |
| ISS-019 | low | open | patch | Quest-reward patch references System.Private.CoreLib; SteamManager patch uses stsfld on an instance field |
| ISS-005 | high | resolved | fidelity | Gameplay modifications and QoL are baked into the core patch with no toggle |
| ISS-014 | high | resolved | offline | Patched game still opens outbound HTTPS connections to the publisher's S3 CDN |
| ISS-008 | medium | resolved | build | Patcher hardcoded D:\Downloads paths; project moved to H:\ |

## ISS-001 — Plaintext API key in re-agent.yaml (root and eeh-unity/)

- Severity: high · State: open · Area: security
- Evidence: secret scan 2026-12-05: re-agent.yaml:24 and eeh-unity/re-agent.yaml:50 contain an 'sk-...' key.
- Plan: Both files are gitignored and excluded from every package. The owner should rotate the key and move it to an environment variable.

## ISS-002 — Shipped _EEH_Patch package is stale vs the live/working build

- Severity: high · State: open · Area: distribution
- Evidence: _EEH_Patch/Managed/Assembly-CSharp.dll sha256 5A8C74BF... vs live and rebuilt 722341E5...; EEHOffline.dll 79360 vs 87040 bytes. The 1.5 GB ElementsEpicHeroes_OfflinePatch.zip (7/31) predates the 8/1 build.
- Plan: Stop shipping prebuilt DLLs by hand. Release packaging is generated from verify_build.py output (the launcher patches from the user's own .orig).

## ISS-004 — UnlockTheDungeon server op has no local handler

- Severity: medium · State: open · Area: offline
- Evidence: inventory: op:UnlockTheDungeon implementation=unhandled. Per the design doc section 9, its DungeonInfo payload needs DungeonLevelHelper.DungeonInfoToBytes.
- Plan: Write an in-process test that triggers a dungeon unlock and see whether it hangs. Then implement the handler by calling the game's own serializer through reflection.

## ISS-006 — ReShade (d3d9.dll) injects into every run and reports effect compile errors

- Severity: medium · State: open · Area: test-env
- Evidence: smoke screenshots 2026-12-05: ReShade 6.7.3 overlay 'There were errors loading some effects'. d3d9.dll is not a game file. It is an optional enhancement, but it is active during faithful-baseline tests.
- Plan: The launcher manages ReShade as an optional enhancement (enable/disable by renaming, reversible). Tests record whether ReShade was active, and baseline tests run with it off.

## ISS-011 — Existing docs are stale or inaccurate

- Severity: medium · State: open · Area: docs
- Evidence: OfflinePatch_Documentation/Wiki say 19 patches (there are 81). eeh-unity/README claims the original Unity was ~2019-2020 (it is 4.6.3f1) and ships placeholder 'starter' scripts without marking them as non-original. The earlier 'verified' tables have no evidence trail.
- Plan: The generated PATCH_MANIFEST/INVENTORY/BENCHMARK replace the hand tables. Earlier claims count as unverified until a test reproduces them. Fix the eeh-unity README to mark the reconstructed parts.

## ISS-012 — Android version not yet provided

- Severity: medium · State: open · Area: android
- Evidence: No APK/OBB found in the project.
- Plan: Blocked on the user supplying the APK (plus split APKs/OBB, if any).

## ISS-013 — Gameplay coverage needs an in-process test driver

- Severity: medium · State: open · Area: testing
- Evidence: The smoke tests cover boot only. 390+ inventory items are untested.
- Plan: Add a scenario runner inside EEHOffline.dll, active only when a test scenario file exists. It loads scenes, calls game APIs, asserts state, and writes JSON results the ledger can read.

## ISS-015 — Quit hangs while ReShade is still compiling effects

- Severity: medium · State: open · Area: enhancement
- Evidence: With d3d9.dll (ReShade 6.7.3) present, the process did not exit within 40 s of Application.Quit (runs 20261205_184229 and _184839). With ReShade set aside it exited in 0.5 s (run 20261205_185331). A no-op patch on SteamManager.Update/OnDestroy was tried first and did NOT help, so it was reverted.
- Plan: Diagnosed but not fixed for the user (their live install still has ReShade). Only quits ~45 s after launch were tested, while ReShade was still compiling 242 effects; a quit after compilation finishes is untested. The cause is the ReShade enhancement, not the game or the patch. Baseline tests run with ReShade off (scenario.py --reshade off, which restores it afterwards). The launcher must expose ReShade as an optional toggle and warn about the quit hang (see ISS-006).

## ISS-018 — Inventory persist appended to AccountState.AddGeneratedItems never runs

- Severity: medium · State: open · Area: patch
- Evidence: Phase 5 review (2026-12-12, static, not proven at run time; the pre-Phase-5 build 7DEA... has it too): AppendCallBeforeLastRet inserts the PersistInventory call before the method's last ret, but that ret is both the finally handler's end and the target of the leave, so the call sits inside the finally range after endfinally and is unreachable. ValidateAllMethods does not catch it.
- Plan: Insert the call at the leave target and retarget the leave (or append it after the handler and move HandlerEnd), add a validator rule against instructions after endfinally or endfilter inside a handler range, then prove with a scenario that generated items persist. Deferred from the Phase 5 fix stage: core IL that Phase 5 did not touch.

## ISS-003 — Patch_Connection_ShowReconnectAlert is a no-op

- Severity: low · State: open · Area: patch
- Evidence: patch_report: status no-op. Connection has no ShowReconnectAlert method; the real one is static AlertManager.ShowReconnectAlert (decompiled line 111930), called from Connection (105773, 105819) and elsewhere (108964, 109025).
- Plan: Write a test that forces a connection-lost path. If no reconnect alert appears, delete the dead patch. If one does, retarget the patch to AlertManager.ShowReconnectAlert.

## ISS-007 — mainData modified in place by _DepthFix/qualitypatch.py

- Severity: low · State: open · Area: preservation
- Evidence: Byte diff against mainData.aa_orig: 4 bytes at 0x919c/0x91e0/0x922c/0x9278, the QualitySettings.antiAliasing values for tiers 2-5. The edit is reversible (qualitypatch.py revert) but was not documented as part of the install state.
- Plan: Track it as an optional graphics enhancement in the launcher. The baseline manifest records both hashes.

## ISS-009 — Unity 'Configuration' dialog blocks first launch

- Severity: low · State: open · Area: ux
- Evidence: smoke run 20261205_175753_smoke_clean: the dialog waited 75 s for input.
- Plan: The test harness presses Play automatically. The launcher should pass resolution settings or pre-seed the screen prefs so players never see the dialog.

## ISS-010 — Diagnostic trace logging ships in the release assembly

- Severity: low · State: open · Area: patch
- Evidence: InjectTraceLogging instruments SceneLoader/AlertManager/Connection/FinishLevel methods. Every call writes a [trace] line to output_log.
- Plan: Keep it, because the smoke tests use [trace] markers. Gate the output behind a logging-level setting in the launcher, and make sure tests still turn it on.

## ISS-016 — Hero.OnDestroy NullReferenceException during application shutdown (original game bug)

- Severity: low · State: open · Area: restoration
- Evidence: Seen at quit in scenario runs 20261205_184229 and 20261205_185331. Hero.OnDestroy dereferences unit.transform.FindChild("OnlyLight") after teardown has already destroyed it. It did not fire during the Home->Map->Forest1->Home transitions in the same runs. The code is unchanged from the original assembly.
- Plan: Low impact (at quit the rest of OnDestroy's cleanup no longer matters). If a test ever catches it during a scene transition, add a restoration patch that null-guards unit/OnlyLight so the observer cleanup still runs. Tracked by system:quit.clean.

## ISS-017 — Faithful mode still differs from the original game in four known ways

- Severity: low · State: open · Area: fidelity
- Evidence: Phase 5 review (2026-12-12) of the Faithful map (every gameplay switch off): 1) the Wizard is present from the start, as offline play always gave it (the original unlocked it through the server); 2) companions get 30% of the leader's real experience, the restored party fix (FixPartyExp), not the original's server share; 3) with SwapResourcesForPackage off the resource shop shows 'Shop unavailable' and buys nothing, where the original ButtonClicked body starts PurchasesTool.BuyProduct, a real-money Steam purchase; 4) with Patch_HeroType_IsAvailable_UnlockAll off the three unreleased heroes are earned by clearing Desert (14), Swamp (23) and Winter (32), where the original never offered them.
- Plan: Items 1, 2 and 4 are offline adaptations the user accepted (4 is the user's decision of 2026-12-07). Item 3 is kept for safety, since no switch may start a real purchase, and awaits the user's approval or another off behaviour. The launcher's Faithful note on the Gameplay screen lists all four.

## ISS-019 — Quest-reward patch references System.Private.CoreLib; SteamManager patch uses stsfld on an instance field

- Severity: low · State: open · Area: patch
- Evidence: Phase 5 review (2026-12-12, static, PEVerify; present in the pre-Phase-5 build 7DEA... too): Patch_UIQuestDetails_OnCompleteQuest_GrantReward imports typeof(List<>) from the patcher's own runtime, so the patched assembly gains a System.Private.CoreLib 10.0.0.0 reference that Unity 4.6 Mono does not have ('Unable to resolve token' at castclass List`1<InvGameItem>); SteamManager::Awake carries stsfld to the instance field m_bInitialized ('Expected static field').
- Plan: Import List<> through the module's own mscorlib reference, use ldarg.0 + stfld in the SteamManager patch, and add a check that the patch adds no assembly reference outside the game's own set. Deferred from the Phase 5 fix stage: core IL that Phase 5 did not touch; prove at run time when fixed.

## ISS-005 — Gameplay modifications and QoL are baked into the core patch with no toggle

- Severity: high · State: resolved · Area: fidelity
- Evidence: patch_classes.json: 4 gameplay_modification patches (unlock all heroes, 60% party exp, x3 replay exp, dead members get exp) and 4 qol patches (no left-click roll, map drag speed, raid intro halved x2) have toggle=false. The spec requires the faithful restoration to be playable without optional changes.
- Plan: Move each one behind a config flag that EEHOffline reads at runtime, the same way skip_tutorial.flag works, with defaults matching the original game. The premium heroes (the Monk, the Duelist, the Engineer) were unreleased placeholders in the original client, never obtainable, so with unlock-all off they need an offline route (decided by the user on 2026-12-07: earned by clearing campaign areas). Mechanism and the launcher side: launcher/BUILD_PROMPT.md 7.7 and phase 5.
- Resolution: Phase 5 (2026-12-12): every gameplay_modification and qol patch, plus the two former hidden core changes (GrantAreaClearPotions, SwapResourcesForPackage), branches at run time on EEHOffline.Flags, read once per process from <game>/eeh_flags.json; an absent file, key, non-bool value or malformed file is the original game. The launcher writes the active profile's file before every Play (Patcher/flags.json is the catalogue; Faithful sets the six gameplay keys false; a bundled Faithful profile is seeded). Evidence: ledger rows launcher.phase5.flags_deploy (2026-12-12T18:24:23, the real deploy), scenario.faithful_flags, scenario.custom_all_on, scenario.qol_off_flags and save.premium_earn (2026-12-12, each with the helper's [EEHFlags] line matching the written map). What Faithful still does not restore exactly is ISS-017.

## ISS-014 — Patched game still opens outbound HTTPS connections to the publisher's S3 CDN

- Severity: high · State: resolved · Area: offline
- Evidence: smoke run 20261205_182616_smoke_returning_l14: psutil saw 16.15.4.223:443 and 52.219.193.136:443 (ESTABLISHED), and the latter reverse-resolves to s3-us-west-1.amazonaws.com. Still present with ReShade set aside (scenario runs 20261205_185331 and _185717: 16.15.x / 52.219.x on port 443), so the traffic comes from the game, not from ReShade's update check. Hardcoded CDN URLs: BannerManager.ShowBannersFirst -> com.zadzen.cdn/android-banner.png (decompiled 137099), and InvDatabase.URL = com.zadzen.cdn/store/database.db (95003). Other WWW sites to audit: 32799, 39769, 86557 (PlayMaker), 109230 (CustomHttpRequest), 135800 (profile pictures), 136600. Connection.HaveInternetConnection is already patched.
- Plan: 2026-12-05 HEAD check: both CDN files (android-banner.png, store/database.db) return 404 Not Found, so they are already lost and there is nothing to archive; the calls only fail. 1) Log every WWW url at runtime to pin down exactly which call fires (a small trace patch). 2) Skip the calls (offline adaptation), so the game opens zero sockets. 3) Re-run smoke.offline.no_network until it passes.
- Resolution: Patch_WWW_OfflineGuard rewrites all 8 new WWW(...) sites in Assembly-CSharp to EEHOffline.NetGuard.Open, which turns http/https into an immediate local failure (the error path the game already takes when a server is down) and logs each blocked URL with its caller. The runtime log shows the S3 traffic came from ZadzenBanner.ShowBannersFirst (promo banner, already 404 upstream, so the visible behaviour is unchanged). After deploying, smoke returning_l14 (20261205_191900), smoke clean (20261205_192044) and the mission scenario (20261205_192202) all recorded zero remote connections. Caveat: sockets are sampled every 0.5 s, so a sub-second connection could be missed; the earlier runs caught the banner traffic every time.

## ISS-008 — Patcher hardcoded D:\Downloads paths; project moved to H:\

- Severity: medium · State: resolved · Area: build
- Evidence: patcher/IlPatcher/Program.cs lines 10-11 (before commit d2767ac).
- Resolution: The patcher now takes the source and output paths as arguments, refuses to overwrite the original, and writes a per-patch report. verify_build.py proves the output is byte-identical to the live DLL.
