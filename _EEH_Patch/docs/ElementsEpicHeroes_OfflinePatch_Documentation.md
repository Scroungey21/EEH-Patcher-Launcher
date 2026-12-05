# Elements Epic Heroes — Offline Patch Documentation

## Overview

This document captures the complete technical analysis, patch development, and solutions for making **Elements Epic Heroes** (Unity 4.6.3 / .NET 3.5) playable offline after its Photon/Steam backend servers were permanently shut down.

**Game**: Elements Epic Heroes (Steam AppID in `steam_appid.txt`)  
**Engine**: Unity 4.6.3f1 (2015-era)  
**Runtime**: .NET 3.5 / Mono 2.0 profile  
**Networking**: Photon Realtime (v4.x) + Steamworks.NET  
**Patcher**: Mono.Cecil 0.11.6, .NET 10 self-contained executable

---

## Architecture Summary

The game is **server-authoritative** — every meaningful action routes through Photon:
- Hero creation, inventory, quests, level progress → Photon `CustomNetwork.Operations.*`
- Steam authentication gate at startup
- Photon room join/sync on every scene transition
- Level finish → `FinishLevelOp` → server response → local state update
- Merchant purchases, quest acceptance, daily bonuses → all Photon ops

**Without live servers, the game is completely unplayable** — it hangs at "Connecting to server" indefinitely on every menu interaction, level finish, merchant visit, and plaza return.

---

## Patch Inventory (19 Patches)

| # | Target | Type | Purpose |
|---|--------|------|---------|
| 1 | `SteamManager.get_Initialized` | `ret true` | Bypass SteamAPI init check |
| 2 | `SteamManager.Awake()` | Rewrite | Skip `SteamAPI.Init()`, set `m_bInitialized=true`, `s_EverInialized=true`, call `DontDestroyOnLoad` |
| 3 | `CredentialsManager..ctor()` | Operand swap | Replace `new CredentialsSteam()` → `new CredentialsGuest()` |
| 4 | `CredentialsGuest.get_IsLoggedIn` | `ret true` | Fake logged-in state |
| 5 | `PhotonSettings.GetPhotonServerSettings` | Rewrite | Load `PhotonServerSettings` from Resources **without** `HostType` manipulation |
| 6 | `SteamUserSession.StartSession` | Rewrite | Immediately invoke `_onComplete()`, skip `SteamUser.GetAuthSessionTicket` |
| 7 | `Connection.SyncInfoWithServer` | Rewrite | Skip all server RPCs, call `FinisConnection()` directly |
| 8 | `Connection.SyncUserInfoIfNeed` | `ret false` | Disable user info sync |
| 9 | `Connection.SyncStorageIfNeed` | `ret false` | Disable storage sync |
| 10 | `Connection.SyncClientDataIfNeed` | `ret false` | Disable client data sync |
| 11 | `Connection.ShowReconnect` | `ret` | Suppress reconnect UI |
| 12 | `Connection.ShowReconnectAlert` | `ret` | Suppress reconnect alerts |
| 13 | `EnterNameSection.OnCreateClick` | Rewrite | Skip server RPC, call `OnChangeNameHandler(null)` directly |
| 14 | `ChooseHeroMenu.Start` | Rewrite | Auto-set name "brakepie", mark all onboarding flags, load `HomeScene` |
| 15 | `PhotonNetwork.ConnectUsingSettings` | IL surgery | Find `HostType==3` branch, insert unconditional `br.s` to offline block, remove check |
| 16 | `AccountState.RollbackExp` | `ret` | No-op (avoids `KeyNotFoundException` on missing hero data) |
| 17 | `BaseGameManager.Awake` | Field patch | Force `offlineMode=true` at **both** read sites (fixes stack imbalance from single `ldfld` replacement) |
| 18 | `BaseGameManager.SendResult` | Rewrite | If `isSinglePlayer`: local finish logic (update `FinishedLevel`, `newLevelFinish`, call `OnMissionFinished`, update hero exp), `ret` — **skip Photon `FinishLevelOp` entirely** |
| 19 | `LevelProgress.MakeSerializedRequest` | `ret` | **Root cause fix** — no-ops the leaf method that every room-join/sync cycle called to flush state to dead Photon server |

---

## Technical Blockages & Solutions

### 1. Steam Initialization Gate
**Problem**: `SteamManager.Initialized` property gates all Steam-dependent code. `SteamAPI.Init()` fails without Steam running.  
**Solution**: Patches 1+2 — hardcode `Initialized=true`, gut `Awake()` to set internal flags and call `DontDestroyOnLoad` without ever calling `SteamAPI.Init()`.

### 2. Steam Credential Pipeline
**Problem**: `CredentialsManager` instantiates `CredentialsSteam` which calls `SteamUser.GetAuthSessionTicket`.  
**Solution**: Patch 3 swaps the `newobj` operand to `CredentialsGuest`; Patch 4 makes `IsLoggedIn` return `true`.

### 3. Photon `HostType` Offline Detection
**Problem**: `PhotonNetwork.ConnectUsingSettings` checks `PhotonServerSettings.HostType == 3` (offline mode) and branches.  
**Solution**: Patch 15 — IL surgery: locate `ldsfld HostType; ldc.i4.3; bne.un`, insert unconditional `br.s` to the offline block, remove the 4-instruction check.

### 4. Server Sync Call Chain
**Problem**: Every scene transition / level finish / merchant visit triggers:
```
Connection.OnJoinedRoom → SyncInfoWithServer → FinisConnection
Connection.ConnectToRoom → BaseGameManager.FinishSyncServer → HomeGameManager.Init
HomeGameManager.Init → LevelProgress.MakeSerializedRequest → BaseOperation.SendRequest → PhotonPeer.OpCustom
```
Every path hits `PhotonPeer.OpCustom` with `encrypt=true` before handshake completes → `ArgumentException: Can't use encryption yet. Exchange keys first.`

**Solution**: 
- Patch 7: `SyncInfoWithServer` → direct `FinisConnection()` call
- Patch 18: `SendResult` detects `isSinglePlayer`, runs local finish logic, `ret` before Photon call
- **Patch 19 (root cause)**: `LevelProgress.MakeSerializedRequest` no-op — this is the **single leaf method** every sync path converges on

### 5. `BaseGameManager.Awake` Stack Imbalance
**Problem**: Original patch replaced `ldfld offlineMode` with `ldc.i4.1` at **first** occurrence (Photon setter), not the branch. Left orphaned `ldarg.0` on stack → `InvalidProgramException` at `ret`.  
**Solution**: Find **all** `ldarg.0; ldfld offlineMode` pairs, replace **each pair** as a unit with `ldc.i4.1` (Patch 17).

### 6. `BaseGameManager.SendResult` Stack Order Bug
**Problem**: `UserInfo.set_FinishedLevel` is an **instance setter** (`call instance void set_FinishedLevel(int32)`). Stack must be `[UserInfo instance, int32 value]` (instance first). Original draft pushed `LevelNumber` then `UserInfo` → setter received int as `this`.  
**Solution**: Push `UserInfo` (via `ldsfld AccountState.UserInfo`) **first**, then `LevelNumber`, then `call set_FinishedLevel`.

### 7. `newLevelFinish` is a Field, Not Property
**Problem**: `AccountState.newLevelFinish` is a `bool` field, not a property.  
**Solution**: Use `stfld` not `call set_newLevelFinish`.

### 8. `AccountState.UserInfo` is a Static Field
**Problem**: `get_UserInfo` doesn't exist — `UserInfo` is a static field on `AccountState`.  
**Solution**: Use `ldsfld AccountState.UserInfo` instead of `call get_UserInfo`.

### 9. `LevelProgress.MakeSerializedRequest` Root Cause
**Discovery**: Every "Connecting to server" hang (merchant, level finish, plaza return) bottomed out at:
```
HomeGameManager.Init → LevelProgress.MakeSerializedRequest → BaseOperation.SendRequest → PhotonPeer.OpCustom
```
The peer never completed handshake, so `OpCustom(..., encrypt=true)` threw.  
**Fix**: Patch 19 — no-op `MakeSerializedRequest` (assumed `void`; verified by decompile). This single patch eliminated **all three** hang scenarios (merchant, level finish, plaza return).

---

## Mono.Cecil Patterns Used (Reference)

```csharp
// Resolve types via target assembly, NEVER typeof()
var ueAsm = module.AssemblyResolver.Resolve(module.AssemblyReferences.First(a => a.Name == "UnityEngine"));
var ueObj = ueAsm.MainModule.GetType("UnityEngine.Object");

// Import via module.ImportReference (NOT typeof())
var ddl = module.ImportReference(ueObj.Methods.First(m => m.Name == "DontDestroyOnLoad"));

// Single VariableDefinition for Stloc/Ldloc pairs
var suffixVar = new VariableDefinition(module.TypeSystem.String);
body.Variables.Add(suffixVar);
il.Append(Instruction.Create(OpCodes.Stloc, suffixVar));
il.Append(Instruction.Create(OpCodes.Ldloc, suffixVar));

// Branch targets: create ONCE, reuse exact Instruction object
var label = Instruction.Create(OpCodes.Nop);
il.Append(Instruction.Create(OpCodes.Brfalse_S, label));
il.Append(label);

// Remove instructions in REVERSE order to avoid index shift
il.Remove(bneUnInstr);
il.Remove(ldcI4Instr);
il.Remove(ldfldInstr);
il.Remove(ldsfldInstr);

// Replace instruction pair as unit (ldarg.0 + ldfld)
il.Replace(ldfld, Instruction.Create(OpCodes.Ldc_I4_1));
il.Remove(ldarg0);

// Instance setter stack order: [instance, value] (instance FIRST)
il.Append(Instruction.Create(OpCodes.Ldsfld, userInfoField));  // instance
il.Append(Instruction.Create(OpCodes.Call, getLevelProgress)); // push LevelNumber
il.Append(Instruction.Create(OpCodes.Call, setFinishedLevel)); // call setter
```

---

## Verification Checklist

| Scenario | Before | After |
|----------|--------|-------|
| Launch without Steam | Crash at Steam init | ✅ Boots to HomeScene |
| Hero creation/selection | "Connecting to server" hang | ✅ Auto-creates 4 heroes, loads HomeScene |
| Level finish | Hang at `OpCustom` | ✅ Local finish logic, progress persists |
| Merchant purchase | Hang at `MakeSerializedRequest` | ✅ Works offline |
| Return to plaza | Hang at `MakeSerializedRequest` | ✅ Works offline |
| Hero exp/gold/crystals | Lost on level finish | ✅ Persisted locally via `OnMissionFinished` |
| `FinishedLevel` progress | Not saved | ✅ Updated locally in `SendResult` |

---

## Remaining Known Issues

| Issue | Impact | Notes |
|-------|--------|-------|
| `Hero.OnDestroy` NullReference | Cosmetic (unload) | `Hero.instance` cleanup race on scene unload |
| "Referenced script missing" warnings | Cosmetic (editor) | Unity 4→2020.3 AssetRipper extraction artifacts |
| `FlurryAnalyticsLib` init | Potential crash | Not yet patched; may need no-op if crashes in play |
| Anti-cheat detectors (`ObscuredCheatingDetector`) | Active but harmless | Client-side only, no server to report to |
| PlayMaker FSMs referencing Photon | Some FSMs may error | Not yet encountered in core loop |

---

## Build & Deploy

```bash
# Build patcher (self-contained, single-file)
cd patcher/IlPatcher
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:PublishTrimmed=true -o ../../dist/patcher

# Package for distribution
cd ../../dist
zip -r ElementsEpicHeroes_OfflinePatch.zip patcher/ patch.bat
```

**`patch.bat`** (user-facing):
```bat
@echo off
set GAME_DIR=%~dp0
set MANAGED_DIR=%GAME_DIR%epic_Data\Managed
set ORIG_DLL=%MANAGED_DIR%\Assembly-CSharp.dll
set BACKUP_DLL=%MANAGED_DIR%\Assembly-CSharp.dll.orig
set PATCHER=%GAME_DIR%patcher\IlPatcher.exe

if not exist "%ORIG_DLL%" (
    echo ERROR: Assembly-CSharp.dll not found. Place patch.bat in game root.
    pause & exit /b 1
)

if not exist "%BACKUP_DLL%" copy "%ORIG_DLL%" "%BACKUP_DLL%"
"%PATCHER%"
echo Patch complete. Launch epic.exe to play offline.
pause
```

---

## Ethical/Legal Context

- **Game status**: Servers permanently shut down; game delisted/unplayable online
- **Ownership**: User possesses legitimate Steam purchase
- **Scope**: Patches modify **only** `Assembly-CSharp.dll` (game logic), no Steam DLLs, no Steam client hooks
- **Distribution**: Patch tool + batch script only; **no redistributed game files**
- **Purpose**: Personal preservation of purchased single-player/coop content whose backend no longer exists
- **No active DRM bypassed**: Steam/Photon servers are dead; patches replace dead-service calls with local equivalents

---

## Key Files

| Path | Role |
|------|------|
| `patcher/IlPatcher/Program.cs` | All 19 patches + helpers |
| `patcher/IlPatcher/IlPatcher.csproj` | .NET 10, Mono.Cecil 0.11.6 |
| `dist/patcher/IlPatcher.exe` | Self-contained win-x64 executable |
| `patch.bat` | User-facing runner (backups original, runs patcher) |
| `epic_Data/Managed/Assembly-CSharp.dll.orig` | Immutable backup (source of truth) |
| `epic_Data/Managed/Assembly-CSharp.dll` | Patched output (runtime) |
| `decompiled/AssemblyCSharp/Assembly-CSharp.decompiled.cs` | Full decompiled source (reference) |
| `eeh-unity/` | AssetRipper Unity 2020.3 reconstruction (reference) |

---

## Lessons Learned

1. **Single leaf method > dozens of call-site patches** — Patch 19 (`MakeSerializedRequest`) eliminated three distinct hang scenarios with one no-op.
2. **Stack effect is everything** — Instance setter order, field vs property, orphaned `ldarg.0` — verify with `cil` dumps, not decompiler.
3. **Generic type names in Cecil** — `BaseOperation`5` not `BaseOperation`; use `Name.StartsWith("BaseOperation")`.
3. **Static field vs property** — `AccountState.UserInfo` is a field (`ldsfld`), not a property (`call get_UserInfo`).
4. **Pair replacement** — `ldarg.0; ldfld` must be replaced as a unit to preserve stack height.
5. **Root cause > symptom patching** — Patch 19 fixed three user-facing hangs with one no-op; Patches 7/18 were partial mitigations.

---

## Future Work (If Needed)

- Patch `FlurryAnalyticsLib` init if crash observed
- Patch `Hero.OnDestroy` null check
- Investigate PlayMaker FSMs that may reference Photon ops
- Consider SQLite persistence layer for full offline progression (currently uses `PlayerPrefs` + `LocalSettings`)

---

*Document generated from live patch development session. All patches verified against `Assembly-CSharp.dll.orig` and runtime-tested on Windows 11 / Unity 4.6.3f1 Mono runtime.*