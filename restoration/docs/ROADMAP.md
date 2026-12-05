# Roadmap

Status as of 2026-12-05. Benchmark is **6.74 / 100** (see BENCHMARK.md). Most of the game is untested, not known to be broken.

## Done in this phase
- [x] Baseline snapshot: game-file hashes and the user's save (`restoration/backups/`)
- [x] Git checkpointing (sources and docs only; secrets and game files excluded)
- [x] Patcher made path-independent, with a per-patch report (applied / no-op / failed)
- [x] Reproducibility proven: rebuilt patch is byte-identical to the live DLL; helper decompiles identically
- [x] Save-guarded boot harness with screenshots and log mining; clean and returning profiles both pass
- [x] Master inventory (408 items), results ledger, weighted benchmark with history
- [x] Generated patch manifest (81 patches, classified) and issue tracker

- [x] In-process scenario runner (TestDriver + scenario.py). First scenario passes: home → map → Forest 1 via the map flag → victory → finish handler → home → graceful quit
- [x] Diagnosed the quit hang: it is caused by ReShade, not the game (ISS-015). Found the publisher CDN calls (ISS-014)

## Next (in priority order)
1. **More scenarios** (ISS-013): drive every map mission through its flag; buy and sell at the merchant (through `ShopSlot.Confirm` etc.) with currency deltas; quest accept/complete/claim; real combat (kill mobs through the damage path, so loot and exp are exercised).
2. **Save/load integrity**: chained runs (profile = previous run's `save_after`) to prove persistence across a real restart, plus kill mid-write.
3. **Zero network** (ISS-014): find each `WWW` caller at runtime, archive the CDN files (needs the owner's OK), and serve them locally or skip the call.
4. **Fidelity split** (ISS-005): move gameplay modifications and QoL behind config flags, defaulting to original behaviour.
5. **UnlockTheDungeon handler** (ISS-004), and settle the dead reconnect-alert patch (ISS-003).
6. **Launcher v1**: detect install, verify against the manifest, patch from `.orig` into staging and swap in, uninstall to the original bytes, Play, profiles, logs. Optional enhancements are managed separately (ReShade, AA, textures).
7. **Mod package format and manager**: manifest schema, platforms, load order, conflicts, per-profile config.
8. **Extraction toolkit**: wrap the existing UnityPy/AssetRipper scripts with a documented format inventory.
9. **Android**: blocked until the APK is provided (ISS-012). Then inspection, Mono vs IL2CPP check, correspondence map, and porting fixes.
