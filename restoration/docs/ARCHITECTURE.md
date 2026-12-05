# Architecture

## What the game is (verified facts)

| Fact | Evidence |
|---|---|
| Unity **4.6.3f1**, Mono / .NET 3.5, 32-bit D3D9 Windows player | `output_log.txt` header, `Managed/` assembly set |
| 50 scenes (Intro … SingleArena) | `mainData` BuildSettings, read with UnityPy (`tools/inventory.py`) |
| Game logic lives in `Assembly-CSharp.dll`, ~2.7 MB, not obfuscated | decompiled with ILSpy into `decompiled/` |
| Server-authoritative design: Photon Realtime + Zadzen operation layer (75 `CustomOperationCode` ops), Steamworks login | decompiled source, `ElementsEpicHeroes_LocalServer_Design.md` |
| Save data: Unity PlayerPrefs at `HKCU\Software\Zadzen Games\Elements: Epic Heroes`, plus `eeh_local.db` under LocalLow | registry and LocalLow inspection |
| Publisher's backend is permanently offline | game hangs at "Connecting" when unpatched (earlier sessions' logs) |

## Components

```
                ┌──────────────────────── launcher (planned) ────────────────────────┐
                │ detect install · verify · patch/unpatch · profiles · mods · play   │
                └───────┬─────────────────────┬──────────────────────┬───────────────┘
                        │                     │                      │
   patcher/IlPatcher (Cecil)        OfflineHelper → EEHOffline.dll     mods (planned)
   reads Assembly-CSharp.dll.orig   in-process "local server":         asset/texture packs,
   writes patched copy + report     RequestAction choke point →        gameplay toggles
   81 patches, IL validation        Handlers (51 ops) + SaveManager
                        │                     │
                        └──────── restoration/tools (tests, inventory, benchmark, docs)
```

### Restoration patch = two artifacts

1. **`Assembly-CSharp.dll`**: the original assembly rewritten by `patcher/IlPatcher` (Mono.Cecil). Patches are listed and classified in `PATCH_MANIFEST.md`. The output is deterministic: rebuilding from source and the `.orig` gives a byte-identical file (`verify_build.py`).
2. **`EEHOffline.dll`**: a net35 helper assembly. A single injected call at the end of `CustomNetwork..cctor` runs `LocalServer.Install()`. That swaps the static `BaseOperation.RequestAction` delegate, which is the one place every backend request passes through, for `LocalServer.Dispatch`. Handlers then synthesize wire-correct responses and route them back through the game's own response pipeline. A handler exception falls back to log-only, so a local-server bug never breaks the game.

### Why IL patching rather than a fake network server

The protocol (Photon + encrypted custom ops) would have to be re-implemented byte for byte. The choke-point swap reuses the game's own request and response objects, which makes it much smaller and safer. (See the design doc, section 2.)

## Testing architecture

| Layer | Tool | Proves |
|---|---|---|
| Static | `verify_build.py` | The shipped binaries are exactly what the sources produce. Every patch changes IL. No broken branches or handlers |
| Boot | `smoke.py` | The game boots with no Steam and no network: first launch reaches the intro mission, a returning save reaches the home village, the local server is installed, and there are no managed exceptions |
| Gameplay | `scenario.py` + `TestDriver` inside `EEHOffline.dll`, active only when `eeh_test/scenario.txt` exists. Commands include `map_start`/`map_next` (open a mission from its map flag), `buy auto\|<id>` (the call the shop's Buy button makes), `victory`, `invoke`, `state` | Missions, purchases and other flows, asserted against live game state. A scenario ends with `quit` (graceful) or `# end: kill` (TerminateProcess) |
| Save/load | `saveload.py` | `restart`/`kill`: a second game boots from the first run's `save_after`; each compared group (currency, inventory, progress) must have changed in the first run and come back identical. `reset`: backup made, save removed, first-launch boot, restore byte-identical |
| Evidence | `runs/<id>/` | Log, screenshots, result.json, and the save before and after |

All results go to the append-only `data/results.jsonl`. The inventory status and the benchmark are computed from it and nothing else.

## Save safety

`SaveGuard` exports the registry key and the LocalLow folder, installs the test profile (`clean`, `current`, or a fixture folder), and in `finally` imports the original back. It was verified to restore the save byte for byte (registry export hash identical). The baseline snapshot in `restoration/backups/` is a second, untouched copy.

## Separation of concerns (target state)

- The core patch is faithful by default. Gameplay modifications and QoL become runtime toggles (ISS-005).
- Optional enhancements (ReShade, AA quality tweak, texture upscale) are managed separately from the core patch and are reversible (ISS-006, ISS-007).
- User data (saves, mods, launcher config) stays outside the game folder.
