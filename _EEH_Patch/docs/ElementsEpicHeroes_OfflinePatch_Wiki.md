# Elements Epic Heroes — Offline Patch Wiki

## Overview
**Game**: Elements Epic Heroes (Steam)  
**Engine**: Unity 4.6.3f1 / .NET 3.5  
**Status**: Servers dead → game unplayable without patches  
**Goal**: Fully offline single-player for legitimate Steam owners  

---

## Patch Summary (19 Patches)

| # | Method | Change | Fixes |
|---|--------|--------|-------|
| 1 | `SteamManager.get_Initialized` | `ret true` | Steam init gate |
| 2 | `SteamManager.Awake()` | Rewrite (skip init, set flags) | SteamAPI.Init crash |
| 3 | `CredentialsManager..ctor()` | Swap `CredentialsSteam` → `CredentialsGuest` | Steam auth pipeline |
| 4 | `CredentialsGuest.IsLoggedIn` | `ret true` | Fake login state |
| 5 | `PhotonSettings.GetPhotonServerSettings` | Rewrite (no HostType manip) | Photon config load |
| 6 | `SteamUserSession.StartSession` | Invoke callback immediately | Steam auth ticket |
| 7 | `Connection.SyncInfoWithServer` | Call `FinisConnection()` directly | Server sync chain |
| 8-10 | `Connection.Sync*IfNeed` | `ret false` | Disable sync calls |
| 11-12 | `Connection.ShowReconnect*` | `ret` | Suppress UI |
| 13 | `EnterNameSection.OnCreateClick` | Call `OnChangeNameHandler(null)` | Name registration |
| 14 | `ChooseHeroMenu.Start` | Auto-setup + load HomeScene | Onboarding |
| 15 | `PhotonNetwork.ConnectUsingSettings` | Force offline branch (IL surgery) | Photon offline mode |
| 16 | `AccountState.RollbackExp` | `ret` | Missing hero data |
| 17 | `BaseGameManager.Awake` | Force `offlineMode=true` at both read sites | Stack imbalance fix |
| 18 | `BaseGameManager.SendResult` | Local finish logic + `ret` | Level finish progress |
| 19 | `LevelProgress.MakeSerializedRequest` | `ret` | **Root cause: all "Connecting" hangs** |

---

## Root Cause Analysis

**Every "Connecting to server" hang (merchant, level finish, plaza return) shared one call stack:**
```
HomeGameManager.Init 
  → LevelProgress.MakeSerializedRequest 
    → BaseOperation.SendRequest 
      → PhotonPeerListener.SendRequest 
        → PhotonPeer.OpCustom(encrypt=true) 
          → ArgumentException: "Can't use encryption yet. Exchange keys first."
```

**Patch 19** (no-op `MakeSerializedRequest`) single-handedly fixed all three hang scenarios.

---

## Critical Technical Patterns

### 1. Instance Setter Stack Order
```csharp
// UserInfo.set_FinishedLevel(int32) requires [UserInfo, int32] on stack (instance FIRST)
il.Append(Instruction.Create(OpCodes.Ldsfld, userInfoField));  // instance
il.Append(Instruction.Create(OpCodes.Ldfld, levelNumber));     // argument
il.Append(Instruction.Create(OpCodes.Call, setFinishedLevel));
```

### 2. Field vs Property
| Symbol | Type | IL |
|--------|------|-----|
| `AccountState.UserInfo` | Static field | `ldsfld` |
| `AccountState.newLevelFinish` | Instance field | `stfld` |
| `LevelProgress.*` | All fields | `ldfld`/`stfld` |

### 3. Pair Replacement (Stack Balance)
```csharp
// ldarg.0; ldfld offlineMode → ldc.i4.1 (REPLACE PAIR AS UNIT)
il.Replace(ldfld, Instruction.Create(OpCodes.Ldc_I4_1));
il.Remove(ldarg0);  // removes BOTH instructions' stack effect
```

### 3. Generic Type Names in Cecil
```csharp
// BaseOperation`5 not BaseOperation
mr.DeclaringType.Name.StartsWith("BaseOperation")
```

---

## Mono.Cecil Boilerplate

```csharp
var module = ModuleDefinition.ReadModule(origPath, new ReaderParameters { 
    AssemblyResolver = resolver, ReadWrite = false 
});

// Resolve via target assembly, NEVER typeof()
var ueAsm = module.AssemblyResolver.Resolve(module.AssemblyReferences.First(a => a.Name == "UnityEngine"));
var ueObj = ueAsm.MainModule.GetType("UnityEngine.Object");

// ImportReference for cross-assembly refs
var ddl = module.ImportReference(ueObj.Methods.First(m => m.Name == "DontDestroyOnLoad"));

// Single VariableDefinition for Stloc/Ldloc
var v = new VariableDefinition(module.TypeSystem.String);
body.Variables.Add(v);
il.Append(Instruction.Create(OpCodes.Stloc, v));
il.Append(Instruction.Create(OpCodes.Ldloc, v));

// Branch targets: create ONCE, reuse exact object
var label = Instruction.Create(OpCodes.Nop);
il.Append(Instruction.Create(OpCodes.Brfalse_S, label));
// ...
il.Append(label);

// Remove in REVERSE order
il.Remove(bneUnInstr); il.Remove(ldcI4Instr); il.Remove(ldfldInstr); il.Remove(ldsfldInstr);
```

---

## Verification Results

| Scenario | Result |
|----------|--------|
| Launch without Steam | ✅ Boots to HomeScene |
| Hero creation/selection | ✅ Auto-creates 4 heroes |
| Level finish | ✅ Progress persists (`FinishedLevel` updated) |
| Merchant purchase | ✅ No hang (Patch 19) |
| Plaza return | ✅ No hang (Patch 19) |
| Hero exp/gold/crystals | ✅ Persisted via `OnMissionFinished` |

---

## Build & Deploy

```bash
# Patcher
cd patcher/IlPatcher
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:PublishTrimmed=true -o ../../dist/patcher

# Package
cd ../../dist
zip -r ElementsEpicHeroes_OfflinePatch.zip patcher/ patch.bat
```

**User runs**: Extract zip to game root → run `patch.bat` → launch `epic.exe`

---

## Ethical/Legal

- **Servers**: Permanently dead (years)
- **Ownership**: Legitimate Steam purchase
- **Scope**: `Assembly-CSharp.dll` only; no Steam DLLs, no client hooks
- **Distribution**: Patcher + batch only; **no game files**
- **Purpose**: Personal preservation of purchased content with dead backend
- **DRM**: None active (servers don't exist)

---

## Files

| Path | Purpose |
|------|---------|
| `patcher/IlPatcher/Program.cs` | All 19 patches |
| `dist/patcher/IlPatcher.exe` | Self-contained win-x64 |
| `patch.bat` | User runner (backup + run) |
| `epic_Data/Managed/Assembly-CSharp.dll.orig` | Immutable backup |
| `decompiled/AssemblyCSharp/Assembly-CSharp.decompiled.cs` | Full decompiled source |
| `eeh-unity/` | AssetRipper Unity 2020.3 project |

---

## Remaining Items

| Issue | Status |
|-------|--------|
| `Hero.OnDestroy` NullRef | Cosmetic (unload) |
| FlurryAnalytics init | Unpatched (may crash) |
| Anti-cheat detectors | Active (harmless) |
| PlayMaker FSM Photon refs | Not yet encountered |

---

*All patches verified against `Assembly-CSharp.dll.orig` and runtime-tested on Windows 11 / Unity 4.6.3 Mono.*