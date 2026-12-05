# Roadmap

Status as of 2026-12-05. Benchmark baseline is **7.8 / 100** (see BENCHMARK.md). Most of the game is untested, not known to be broken.

## Done in this phase
- [x] Baseline snapshot: game-file hashes and the user's save (`restoration/backups/`)
- [x] Git checkpointing (sources and docs only; secrets and game files excluded)
- [x] Patcher made path-independent, with a per-patch report (applied / no-op / failed)
- [x] Reproducibility proven: rebuilt patch is byte-identical to the live DLL; helper decompiles identically
- [x] Save-guarded boot harness with screenshots and log mining; clean and returning profiles both pass
- [x] Master inventory (408 items), results ledger, weighted benchmark with history
- [x] Generated patch manifest (81 patches, classified) and issue tracker

## Next (in priority order)
1. **In-process scenario runner** (ISS-013). This is the gate for most of the score. It is a `TestDriver` in EEHOffline, active only when `eeh_test_scenario.json` exists. First scenarios:
   load every scene and check for exceptions; finish a mission and assert exp, gold and FinishedLevel;
   buy and sell at the merchant and assert currency deltas; equip and restart to check persistence; accept, complete and claim a quest.
2. **Save/load integrity suite**: restart persistence, kill mid-write, reset.
3. **Fidelity split** (ISS-005): move gameplay modifications and QoL behind config flags, defaulting to original behaviour.
4. **UnlockTheDungeon handler** (ISS-004), and settle the dead reconnect-alert patch (ISS-003).
5. **Launcher v1**: detect install, verify against the manifest, patch from `.orig` into staging and swap in, uninstall to the original bytes, Play, profiles, logs. Optional enhancements are managed separately (ReShade, AA, textures).
6. **Mod package format and manager**: manifest schema, platforms, load order, conflicts, per-profile config.
7. **Extraction toolkit**: wrap the existing UnityPy/AssetRipper scripts with a documented format inventory.
8. **Android**: blocked until the APK is provided (ISS-012). Then inspection, Mono vs IL2CPP check, correspondence map, and porting fixes.
