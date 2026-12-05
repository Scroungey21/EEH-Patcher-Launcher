# Roadmap

Status as of 2026-12-05. Benchmark is **12.15 / 100** (see BENCHMARK.md). Most of the game is untested, not known to be broken.

## Done in this phase
- [x] Baseline snapshot: game-file hashes and the user's save (`restoration/backups/`)
- [x] Git checkpointing (sources and docs only; secrets and game files excluded)
- [x] Patcher made path-independent, with a per-patch report (applied / no-op / failed)
- [x] Reproducibility proven: rebuilt patch is byte-identical to the live DLL; helper decompiles identically
- [x] Save-guarded boot harness with screenshots and log mining; clean and returning profiles both pass
- [x] Master inventory (408 items), results ledger, weighted benchmark with history
- [x] Generated patch manifest (81 patches, classified) and issue tracker

- [x] In-process scenario runner (TestDriver + scenario.py). First scenario passes: home → map → Forest 1 via the map flag → victory → finish handler → home → graceful quit
- [x] Zero network: NetGuard blocks every http/https `WWW` (ISS-014 resolved)
- [x] Save/load integrity (`saveload.py`): restart, hard kill and reset all pass. Restart covers gold, the shared item bag and FinishedLevel; crystals, teeth, equipped items and hero exp are not exercised yet, so the three persist items stay `partial`
- [x] Launcher concept GUI and build prompt (`launcher/`)
- [x] Diagnosed the quit hang: it is caused by ReShade, not the game (ISS-015). Found the publisher CDN calls (ISS-014)

## Next (in priority order)
1. **More scenarios** (ISS-013): drive every map mission through its flag; buy and sell at the merchant (through `ShopSlot.Confirm` etc.) with currency deltas; quest accept/complete/claim; real combat (kill mobs through the damage path, so loot and exp are exercised).
2. **Save/load gaps**: a scenario that changes crystals and teeth, equips an item and earns hero exp (real combat), so the three persist items can leave `partial`; a kill timed inside a write.
3. **Launcher build**: follow `launcher/BUILD_PROMPT.md` phase by phase. Stack is a .NET 10 app with Avalonia 12. The launcher core becomes the single owner of save backup, restore and reset, deploy, and verify. `saveguard.py`, `deploy.py` and `verify_build.py` switch to `eeh-core` after parity tests (BUILD_PROMPT §8, phases 2 and 3). The remaining open questions are in section 14.
4. **Fidelity split** (ISS-005): move gameplay modifications and QoL behind config flags, defaulting to original behaviour.
5. **UnlockTheDungeon handler** (ISS-004), and settle the dead reconnect-alert patch (ISS-003).
6. **Launcher v1**: see item 3 and `launcher/BUILD_PROMPT.md`.
7. **Mod package format and manager**: manifest schema, platforms, load order, conflicts, per-profile config.
8. **Extraction toolkit**: wrap the existing UnityPy/AssetRipper scripts with a documented format inventory.
9. **Android**: blocked until the APK is provided (ISS-012). Then inspection, Mono vs IL2CPP check, correspondence map, and porting fixes.
