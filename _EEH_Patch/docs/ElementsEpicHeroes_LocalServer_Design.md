# Elements: Epic Heroes — Full Local Server Design

Status: **P0-P5 implemented & smoke-tested** (choke-point swap live since a prior session;
this session replaced the log-only P0 `Dispatch` with real per-op handlers covering 50 of the
75 `CustomOperationCode` values — every op with a live, reachable call site that isn't already
fully bypassed by an existing IL patch). Authoritative reference for replacing the dead Photon +
custom backend with a fully local operation server so player data saves and every
server-dependent feature works offline.

**Architecture correction vs. the original P0 plan below**: handlers do NOT use
`EEHOffline.Db` (file-backed store) for gameplay state. Investigation this session found the
game already has a working local save path -- `AccountProgress.SynchronizeWithServer` was
patched in a prior session to call `LocalData.SaveToDisk()` directly -- so handlers mutate live
`AccountState`/`HeroData`/`Funds` objects via reflection (the same pattern `SaveManager.BuyOffline`
already used) and persist through that existing mechanism instead of a second, parallel store.
`Db.cs`/`LocalServer.Store` still exists and opens cleanly (kept for any future op that
genuinely needs table-shaped state with no natural home in the game's own save), but is
currently unused by any handler. See §10 for the full per-op implementation map.

This supersedes the piecemeal per-method IL redirects (`LevelProgress.MakeSerializedRequest`,
`BaseGameManager.SendResult`, `AccountProgress.SynchronizeWithServer`, the merchant/party
hooks, etc.) with **one** interception point plus managed handlers.

---

## 1. How the game talks to the server today

All gameplay↔backend traffic is a request/response RPC over Photon. Every request is a
`CustomOperation` (≈70 of them). The plumbing (from `Zadzen.Operations.Unity3d.dll` +
`Assembly-CSharp`):

```
CustomNetwork.Operations.<Op>.SendRequest(onResponse, request, onFail)
  -> BaseOperation<T,TR>.SendRequest(onResponse, request.ToDictionary(), onFail)
       OnResponseHandler = onResponse; OnFail = onFail;
       BaseOperation.RequestAction(Code, opParameters, IsEncrypted)   // <-- SINGLE CHOKE POINT
```

`BaseOperation.RequestAction` is a **static** `Func<byte, Dictionary<byte,object>, bool, bool>`.
It is assigned exactly once, in `CustomNetwork`'s static constructor
(`Assembly-CSharp.decompiled.cs` ~line 137861):

```csharp
BaseOperation.RequestAction = PhotonPeerListener.Instance.SendRequest;   // Photon send (DEAD)
```

Responses arrive asynchronously and are dispatched by op-code back to the waiting operation
instance (~line 137869):

```csharp
CustomNetwork.OnOperationResponse(CustomOperationResponse r):
    if (Operations.TryGetOperation(r.OperationCode, out var op)) op.OnOperationResponse(r);

BaseOperation.OnOperationResponse(r):
    if (r.ReturnCode != 0) CallFailHandler(r.ReturnCode, r.Parameters);
    else CallHandler(r.Parameters);          // -> OnResponseHandler((TR)Activator.CreateInstance(typeof(TR), dict))
                                             // -> PostProcess(dict) (ChangePropertiesDTO)
```

**Key consequence:** a request is *fully specified* by `(opCode, Dictionary<byte,object> params)`,
and a response is *fully specified* by `(opCode, returnCode, Dictionary<byte,object> params)`.
Requests/responses are DTOs with `ToDictionary()` (write) and a `(Dictionary<byte,object>)`
constructor (read). Field codes are the `[DataMember(Code = N)]` byte tags (e.g. `BuyItemRequest.TypeId`
= code 184, `BuyItemResponse.Items` = code 175). So the local server only needs to read/write
these dictionaries — **no Photon, no sockets, no protocol.**

### Data model touched by responses
- `AccountState` (static): `UserInfo` (id, PartyName, Funds, HealthPotions, ManaPotions,
  HeroId, FinishedLevel, LocalQuestStatus…), `heroes` dict (`HeroData` by id), `CommonItems`
  (`List<InvGameItem>`), `Progress` (`AccountProgress`: HomeTutorial flags, etc.), `LocalSettings`.
- `HeroData`: Id, AccountId, AccountName, Type, Exp, skills[3], HeroInventory (`Inventory`,
  `useCommon`), partyIds.
- `Common.Types.Funds`: Gold, Crystal, Teeth.
- `Storage` (Zadzen.Storage): versioned KV of game-data tables (item stats, xp curve, mob
  stats, shops, chests, quest consts) — seeded offline from `Resources/StorageOffline_<server>`.

---

## 2. Target architecture — in-process local server (no network)

For a single-player offline game the "server" should be an **in-process handler**, not a
localhost daemon. One delegate swap + a set of managed handlers backed by SQLite.

```
                    game code (unchanged)
                          │  CustomNetwork.Operations.<Op>.SendRequest(...)
                          ▼
        BaseOperation.RequestAction  ──►  LocalServer.Dispatch(code, reqParams, enc)
                                              │  1. decode request dict
                                              │  2. read/mutate SQLite (EEHOffline.Db)
                                              │  3. build response dict
                                              ▼
        CustomNetwork route  ◄──  LocalServer.Respond(code, returnCode=0, respParams)
          Operations.TryGetOperation(code).OnOperationResponse(...)
                          │
                          ▼
                    game's OnResponse / OnFail handler (unchanged)
```

Implemented entirely inside **`EEHOffline.dll`** (the helper already deployed). The only IL
change is redirecting `RequestAction` (and neutralizing the Photon connect path, already done).

### Why not a real localhost server?
A real Photon-compatible server means reimplementing the Photon binary protocol + auth +
room model for zero benefit (no multiplayer to preserve). The in-process handler is simpler,
synchronous, crash-free, and needs no ports/permissions. (If networked multiplayer were ever a
goal, the same `LocalServer.Dispatch` logic could be lifted behind a socket later — the handler
signature is transport-agnostic.)

---

## 3. Store schema (`%persistentDataPath%/eeh_local.db`)

**Storage engine decision (resolved):** SQLite is *not available* in this runtime — the shipped
`epic_Data/Managed` has no `Mono.Data.Sqlite.dll`, no native `sqlite3.dll`, and no `System.Data.dll`,
and the player is 32-bit on the embedded Unity 4.6.3 **Mono 2.0** runtime. Bundling native SQLite
into that dead runtime is fragile (native-load failure would break launch). So the store is a single
self-describing **binary file** (`EEHOffline.Db`, pure `System.IO`), atomically written (temp file +
replace), round-trip tested (`DbTest/`). The API is intentionally table-shaped (below) so the backing
engine could later be swapped for real SQLite with no handler changes. Logical schema:

```sql
-- singleton account row
CREATE TABLE account (
  id            INTEGER PRIMARY KEY CHECK (id = 1),
  party_name    TEXT,
  leader_hero   INTEGER,       -- UserInfo.HeroId
  gold          INTEGER, crystal INTEGER, teeth INTEGER,
  health_potions INTEGER, mana_potions INTEGER,
  finished_level INTEGER,      -- max campaign level cleared
  local_quest_status INTEGER,
  client_data   BLOB,          -- LocalData.ToBinaryData() opaque blob (GetClientData/UpdateClientData)
  storage_version INTEGER
);

-- one row per owned hero (offline heroes: ids 0..3)
CREATE TABLE hero (
  id       INTEGER PRIMARY KEY,
  type     INTEGER,            -- HeroType
  exp      INTEGER,
  skill0   INTEGER, skill1 INTEGER, skill2 INTEGER,
  party_ids TEXT               -- csv of buddy ids
);

-- inventory (shared CommonItems + per-hero equipped)
CREATE TABLE item (
  uid         INTEGER PRIMARY KEY,   -- InvGameItem.uid (monotonic)
  hero_id     INTEGER,               -- NULL => CommonItems (shared bag)
  base_id     INTEGER,               -- InvBaseItem.id16
  level_count INTEGER,               -- itemLevelOrCount
  equipped    INTEGER,               -- 0/1
  slot        INTEGER                -- EquippedSlotType when equipped
);

-- quests (accepted / progress / local quest state)
CREATE TABLE quest (
  id       INTEGER PRIMARY KEY,
  type     INTEGER,
  status   INTEGER,                  -- TaskStatusType
  data     TEXT
);

-- account progress flags (tutorials, unlocked heroes, dungeon unlocks, tower floor…)
CREATE TABLE progress (key TEXT PRIMARY KEY, value TEXT);

-- game-data storage KV (mirror of Zadzen Storage; lets us fully own data offline)
CREATE TABLE storage_kv (key INTEGER PRIMARY KEY, value BLOB, version INTEGER);

-- misc counters (uid allocator, random seed, timestamps)
CREATE TABLE meta (key TEXT PRIMARY KEY, value TEXT);
```

`item.uid` allocator lives in `meta`. `storage_kv` optional (registry seed already works);
including it lets the local server own the economy tables too.

---

## 4. Operation catalog & handler plan

Grouped by what the local server must do. Codes from `CustomOperationCode` (byte).

### A. Persistence-critical (read/write SQLite, must return correct data)
| Op (code) | Handler behavior |
|---|---|
| `Authenticate`(230)/`ConnectAuth`(160)/`Registrate`(202) | Return success; ensure account row exists (create on first run). |
| `UserInfo`(201)/`UserHeroes`(137) | Read account+heroes → response dict (funds, potions, party name, hero list w/ exp/skills/inventory). |
| `GetClientData`(154)/`UpdateClientData`(155) | Read/write `account.client_data` blob (opaque `LocalData`). |
| `BuyItem`(198) | Deduct funds by `InvBaseItem.BuyPrice`; insert `item`; return `Items` list. (Currently done ad-hoc in `SaveManager.BuyOffline`; fold in here.) |
| `SellItem`(197) | Remove `item`; credit `gold += floor(price*0.5)`; return updated funds. |
| `ExtendItem`(196) | Craft/gem upgrade: consume gem, bump target item level; persist. |
| `UpdateInventory`(190) | Persist equipped layout for a hero (array of uid→slot). |
| `UseItem`(189) | Consume potion/scroll (decrement count / delete uid). |
| `FinishLevel`(188) | Credit looted gold/crystal/bags/exp; bump `finished_level`; grant drop items; return rewards. |
| `FinishRaid`(168)/`FinishTheDungeon`(146)/`FinishTowerLevel`(157)/`FinishSingleArena`(139) | Same reward-credit pattern per mode. |
| `UpgradeSkill`(182) | Deduct funds; `hero.skillN++`; persist. |
| `UnlockHero`(145) | Deduct funds; insert hero row (id 0..3 already exist; others). |
| `BuyHeroForParty`(167)/`ChangeHero`(200) | Set party member / `account.leader_hero`. |
| `ChangeName`(199) | Set `account.party_name`. |
| `BuyResources`(183)/`StartBuyResources`(141) | Premium purchase — **offline: grant package for free** (or gold) since Steam billing is dead. |
| `Revive`(181) | Deduct/allow revive; no persistent state beyond counter. |
| `AcceptQuest`(176)/`CompleteQuest`(185)/`CancelQuest`(184)/`ChangeLocalQuest`(153)/`QuestList`(186)/`TalkNpc`(175) | Quest table CRUD + reward credit on complete. |
| `MagicBox`(166) | Roll reward from chest table; grant; return items. |
| `SyncStorage`(148) | Return "already current" (version match) so no server delta is expected. |
| `EnterTheTower`(156)/`UnlockTheDungeon`(147) | Set progress flags; return floor/state. |

### B. Stub/no-op (return empty success — social/rating/telemetry/ads, meaningless offline)
`RelationList`(179), `ChangeRelation`(178), `OnlineFriends`(171), `UpdateFBFrieds`(151),
`SendMessage`(180), `RatingList`(177), `HeroProfile`(174), `HeroesForParty`(170),
`SetHeroForDefenderArena`(140), `StartSingleArena`(136), `GetSingleArenaHeroes`(138),
`GetRecommendedCastle`(144), `CastleLevelInfo`(172), `SocialShare`(152), `Achievements`(150),
`UploadClientLog`(149), `Fyber`(142)/`FyberTransaction`(143), `GameEventList`(165)/
`GameEventInfoList`(164)/`GameEventReward`(162), `ChangeLanguage`(159), `UpdateBaseItems`(187),
`DisConnectAuth`(158), `Cheat`(173).
→ Return `returnCode 0` + minimal/empty params so the game's handler proceeds without error.

### C. Session/lobby (already neutralized by existing offline patches)
`Join/Leave/CreateGame/JoinGame/JoinRandomGame/JoinLobby/…` — Photon room ops; the offlineMode
patches (`PhotonNetwork.offlineMode = true`, `Connection` sync no-ops) already cover these.

---

## 5. Response synthesis (the only fiddly part)

Each response `TR` is built by `Activator.CreateInstance(typeof(TR), dict)` — so the local
handler must produce a `Dictionary<byte,object>` with the exact `[DataMember(Code=N)]` tags the
response DTO reads. Two ways to get them right:

1. **Reflect the DTO** in `EEHOffline`: read `TR`'s `[DataMember]` attributes to learn each
   field's code + type, then fill the dict. Robust, self-documenting.
2. **Round-trip a constructed DTO**: build the response object via its normal constructor and
   call its `ToDictionary()` (BaseResponse provides it) to get the dict. Preferred where a public
   constructor exists (e.g. `BuyItemResponse(List<Dictionary<byte,object>> items)`), because it
   guarantees tag/type correctness.

`PostProcess` also constructs a `ChangePropertiesDTO` (`TR1`) from the same dict and calls
`OnPostProcessHandler` — include the property-change tags it expects (funds deltas etc.) or set
`OnPostProcessHandler` to a no-op via the bootstrap.

`ItemResponseData` / `HeroResponseData` already provide `Serialize`/`Deserialize` and
`SerializeMany` between game objects and these dictionaries — reuse them so the local server
speaks the game's exact wire format for items/heroes.

---

## 6. Interception & bootstrap

Add to `EEHOffline`:

```csharp
public static class LocalServer {
    static Db _db;                        // SQLite wrapper
    public static void Install() {
        _db = Db.Open(Path.Combine(Application.persistentDataPath, "eeh_local.db"));
        _db.EnsureSchema();
        // reflection: BaseOperation.RequestAction = Dispatch
        var baseOp = Asm.GetType("Common.Operations.BaseOperation") ?? FindBaseOperation();
        var prop = baseOp.GetProperty("RequestAction", BindingFlags.Static|BindingFlags.Public);
        var del = BuildFuncDelegate(prop.PropertyType, (Func<byte,Dictionary<byte,object>,bool,bool>)Dispatch);
        prop.SetValue(null, del, null);
    }
    static bool Dispatch(byte code, Dictionary<byte,object> req, bool enc) {
        var resp = Handlers.Handle(code, req, _db);     // returns (returnCode, respParams)
        CustomNetwork_Route(code, resp.Code, resp.Params);   // reflect CustomNetwork.OnOperationResponse
        return true;
    }
}
```

**Install point:** call `LocalServer.Install()` after `CustomNetwork` static ctor has run
(which sets `RequestAction` to Photon). Cleanest: patch `CustomNetwork..cctor` tail, or hook an
early `Awake` (e.g. `SteamManager.Awake`, already patched) to call `LocalServer.Install()`.

`CustomNetwork_Route`: `CustomNetwork.OnOperationResponse(CustomOperationResponse)` is private;
call it via reflection, or call the public `Operations.TryGetOperation(code, out op);
op.OnOperationResponse(new CustomOperationResponse(code, rc, dict))`. `CustomOperationResponse`
has a `(byte, short, Dictionary)` ctor.

**Timing:** handlers run synchronously inside `SendRequest`. The game already tolerates this
(offline mode elsewhere calls handlers inline). If any caller assumes async (shows a loading
alert then waits), synchronous completion just hides it immediately — fine. If a specific op
needs a frame delay, marshal via a tiny coroutine runner MonoBehaviour.

---

## 7. Migration from current registry persistence

Today offline data lives in registry PlayerPrefs (`offline_*` keys) + Zadzen Storage in
registry. Migration:
1. On first `LocalServer.Install()`, if `eeh_local.db` absent but registry `offline_*` keys
   exist → import them into `account`/`hero`/`item` tables (one-time).
2. Keep `Storage`/`StorageClient` as-is initially (registry-seeded from `StorageOffline_*`);
   optionally migrate `storage_kv` into SQLite in a later phase for full ownership.
3. Once SQLite is authoritative, retire the ad-hoc IL redirects
   (`MakeSerializedRequest`, `SendResult`, `ChooseHeroMenu.Start` restore block, merchant hooks,
   `GrantTutorialScroll`) — their logic becomes `BuyItem`/`FinishLevel`/`UserInfo` handlers.
   Keep the offline/Steam/Photon-bypass patches (they're orthogonal).

---

## 8. Implementation phases

- **P0 — scaffold** ✅ DONE (prior session): `EEHOffline.Db` file-backed store; `LocalServer.Install()`
  (injected at `CustomNetwork..cctor` tail) reflectively repoints `BaseOperation.RequestAction` ->
  `LocalServer.Dispatch`. Validated live: choke point captured, store opens, ops logged.
- **P1-P5 — real handlers** ✅ DONE (this session): `Dispatch` now calls `Handlers.Handle(code, opName, req)`
  (a pure switch, no handler-local try/catch by design) wrapped in ONE outer try/catch in
  `LocalServer.Dispatch` — any handler exception, or an op with no `case`, falls back to the
  original P0 log-only behavior for THAT op only, so a mistake in one handler can never take
  down another op or boot. New files: `Reflect.cs` (shared cross-assembly reflection utility),
  `GameTypes.cs` (typed facade over `AccountState`/`HeroData`/`Inventory`/`InvGameItem`/`Funds`/
  `InvDatabase` + the game's own reward-formula helpers), `Wire.cs` (the `CustomParameterCode`
  byte-registry constants, `ItemDict`/`HeroDict` wire encoders, and `Respond()` which routes a
  built response back through `Operations.TryGetOperation(code,...).OnOperationResponse(...)` —
  the SAME pipeline a real Photon reply would have used, so every existing unmodified
  `OnResponse`/`OnFail`/`PostProcess` handler in the game runs exactly as designed),
  `Handlers.cs`/`Handlers.Economy.cs`/`Handlers.Progression.cs` (per-op logic).
  See §10 for the full 75-op coverage table. **Validated**: clean build, deployed
  `EEHOffline.dll`, headless smoke run — 0 exceptions, and `[LocalServer] op=179 (RelationList)
  params=0 -> handled rc=0` with no follow-on error, proving the full
  `Dispatch -> Handlers.Handle -> Wire.Respond -> Operations.TryGetOperation ->
  BaseOperation.OnOperationResponse` chain executes cleanly end-to-end in the live process (not
  just that it compiles). Deeper per-op behavior (economy math, quest bitmask, hero unlock)
  needs the user's windowed playtest to exercise UI-gated call sites headless can't reach.
- **P6 — cleanup (not started)**: once the user confirms P1-P5 are stable, consider retiring the
  ad-hoc IL redirects that duplicate now-working ops (e.g. `Merchant_OfflineBuy` vs a real
  `BuyItem` handler) — deferred because the existing patches are proven-working and the two
  systems don't conflict (patched call sites never reach `RequestAction` at all, so `Dispatch`
  never sees them; see §10 "already bypassed" column).

## 9. Risks / notes
- **Determinism**: reward math reuses the game's OWN formula methods via reflection
  (`FinishRaidHelper.GetFunds`, `AbilityHelper.GetFunds`, `HeroHelper.GetHeroPriceUnlock`,
  `LocalQuest.GetReward`) — never reimplemented/guessed, per the project's "no fabricated
  numbers" constraint.
- **`ChangePropertiesDTO` side-channel is load-bearing, not cosmetic**: several ops' own
  response DTOs carry NO funds/exp field at all (`SellItemResponse`, `UpgradeSkillResponse`) —
  their real server counterpart credits currency purely via `ChangeGold`/`ChangeCrystal`/
  `ChangeTeeth` (the game's `PhotonPeerListener.UpdateChangedProperties`, unmodified, applies
  them as **absolute new totals** via `Funds.Set`, confirmed by reading its body). Handlers set
  these AND mutate `AccountState.UserInfo.Funds` directly (belt-and-suspenders); both paths
  converge on the identical absolute value, so doing both is idempotent, not double-crediting.
- **`UpdateReceivedHeroes(heroes, inventory)` footgun (verified by reading its body)**: passing a
  non-null `Inventory` list makes the client **replace** `AccountState.CommonItems` wholesale
  (`CommonItems.Clear()` then re-add exactly what was sent). `ChangeHero` must omit `Inventory`
  entirely (leave it `null`) to avoid wiping the shared item bag; `UnlockHero` must resend the
  FULL current `CommonItems` snapshot, not a delta.
- **One op still deliberately left unimplemented for safety**: `UnlockTheDungeon`
  (`DungeonInfo` is a non-optional `byte[]` built via a schema-driven serializer,
  `Methods.ToByteArray(DungeonInfoDescription, DungeonProgress[])`). A byte-correct payload is
  achievable without hand-guessing the wire format — `DungeonLevelHelper.DungeonInfoToBytes
  (object[])` wraps that exact serializer and could be called via reflection — but the correct
  `DungeonProgress[]` default-state contents (per `DungeonType`) weren't pinned down this
  session. Falls through to the safe P0 log-only path (unchanged, no regression).
  `FinishTowerLevel` (`TowerInfo`, an `int`) was resolved: `FinishTowerLevelHelper.ParseTowerInfo`
  showed `towerInfo = score*1000 + towerLevel` — trivial to construct safely (score=0, honest:
  no ranking system implemented; towerLevel echoes the client's own reported floor).
- **No fabricated multiplayer content**: `BuyHeroForParty`/`HeroesForParty`/`StartSingleArena`/
  `GetSingleArenaHeroes`/`SetHeroForDefenderArena`/`RelationList`/`RatingList`/`HeroProfile` are
  "view/interact with other players" features with no offline meaning (no other players exist)
  — implemented as honest empty-but-valid acks, not populated with invented opponents/friends.
- **No fabricated quest content**: `AccountState.ServerQuests` (the non-local quest board) is
  only ever populated from a real `QuestListResponse`; no quest-generation/rotation engine is
  implemented (would require inventing daily-quest timing/eligibility this handler has no
  authoritative source for), so `QuestList` honestly returns an empty list rather than fabricated
  quests. `AcceptQuest`/`CompleteQuest`/`CancelQuest`/`TalkNpc` are consequently unreachable in
  practice today but are still implemented (safe acks) so a click never hangs. `ChangeLocalQuest`
  (the CLIENT-authoritative onboarding quest system — "change leader", "upgrade weapon", etc.) IS
  fully implemented: bit-packing verified against `LocalQuestsBase.IsAccepted/IsCompleted/
  IsRewarded`, reward amounts read from the game's own `LocalQuest.GetReward(LocalQuests)` table.
- **Synchronous reentrancy**: unchanged from the original design — a handler that itself triggers
  another `SendRequest` would not deadlock (no shared lock held across the callback), though no
  current handler does this.

## 9a. Bugs found via user report + decompiled-source investigation (post-P5)

Player-facing bugs reported after P0-P5 shipped. Each was root-caused by reading the actual game
code (not guessed), fixed, and backed by more detailed runtime logging so a future capture can
confirm the fix or reveal a different cause.

### Round 3 — THE real inventory root cause: account-identity mismatch (fixes #1 buy-invisible, #2 hero-switch, #3 empty-inventory in ONE change)

The round-2 `CompareTo` fix was correct but **not** the reason the inventory stayed empty. The
windowed log (`bought Stoneskin id=37, funds 109->9, registered=True itemsInInventoryNow=3`) proved
the buy succeeds at the data layer, yet the screen still crashes:

```
NullReferenceException
  at UIInventory.OpenInventory (HeroType heroType)
  at UIInventory.Awake ()
...ScreenController:LoadScreen <- <ShowItemBoughtAlert>...m__86 <- DelegateButton:OnClick
NullReferenceException at GenericSlotContainer`1[T].ClearSlots () <- UIInventory.Filter (x4)
```

**Root cause (proven by execution order, then confirmed by a runtime log line):** `OpenInventory`
throws at its FIRST data access —
`items = new List<InvGameItem>(AccountState.GetHeroViewByType(currentHeroType).HeroInventory.Items)`
— *before* `slots = new List<>()` runs, which is why the later `Filter -> ClearSlots` iterates a
still-null `slots` (proving the throw is on the `items=` line, not in `Sort()`/`CompareTo`).
`GetHeroViewByType(type)` calls `GetHeroIdByType`, which only matches heroes where
`value.AccountId == UserInfo.Id`, else returns `-1 -> null`. The dev-offline bootstrap builds the
4 party heroes with `HeroData.CreateNewHero`, which **hard-codes `AccountId = 1`**, while
`AccountState.UserInfo` is a fresh `new UserInfo()` with `Id = 0` that the patched
`ChooseHeroMenu.Start` restores funds/potions into but **never assigns an Id**. So `1 != 0` breaks
every "is this hero mine?" filter:
- `GetHeroViewByType` returns null -> `OpenInventory` NRE (empty/dead inventory, bought items
  invisible). `CurrentHero` still works because it is `heroes[UserInfo.HeroId]` with no AccountId
  filter — which is exactly why the buy's data-layer verification passed while the screen died.
- `ChooseHeroMenu.OnHeroSelectionConfirm` (patched) does `SetLeader(GetHeroIdByType(type))` ->
  `SetLeader(-1)` -> `heroes[-1]` KeyNotFound -> **"failed to switch main playable character" (#2)**.

**Fix — `SaveManager.EnsureAccountIdentity()`:** set `UserInfo.Id = CurrentHero.AccountId` when they
differ (idempotent, null-safe, logged). CurrentHero is by definition one of the player's own heroes,
so its AccountId is the correct owner id; this makes the `AccountId == UserInfo.Id` filter behave
**as designed** — owned heroes match, un-owned heroes (never in the dict) still return -1 so
`AccountState.IsHeroLocked` (which relies on `GetHeroIdByType == -1`) stays correct. A blind
type-only fallback in `GetHeroIdByType` was rejected precisely because it would have broken hero
locking. The fix is forward-compatible with real server data (the normal `HeroData` ctors set
`AccountId = data.UserId`, so once UserHeroes/UserInfo are served locally with a consistent id, the
reconciliation is a no-op).

Hooked in two places:
1. **Global (primary):** `Patch_BaseGameManager_Awake_RestoreHeroExp` already injects right after
   `SetLeader` in `BaseGameManager.Awake` — and `Patch_BaseGameManager_Awake` forces
   `offlineMode = true` (`ldc.i4.1`), so that branch (create 4 heroes + SetLeader) runs on EVERY
   scene load. Appended `call EnsureAccountIdentity` after `SanityClampPartyExp`.
2. **Insurance:** `Patch_UIInventory_OpenInventory_EnsureIdentity` prepends the same call to the
   first instruction of `OpenInventory`, so the screen can never NRE from identity no matter how
   `AccountState` was (re)initialized.

**Verified at runtime (headless, 0 exceptions):**
`[OfflinePatch] EnsureAccountIdentity: UserInfo.Id 0 -> 1 (match leader AccountId; ...)` — confirms
the exact mismatch and the reconciliation firing at HomeScene load.

### Round 3b — merchant buy converted to FULL SERVER EXCHANGE (normal player mode)

Per the objective of dropping the ad-hoc dev-offline hacks, `Inventory.BuyItem` (Jahi + all
alchemy/gear/general shops) now runs the game's ORIGINAL `BuyItemOp.SendRequest ->
OnBuyItemHandler` round-trip instead of the direct `SaveManager.BuyOffline` rewrite.

The blocker was timing: `BaseOperation.SendRequest` calls `RequestAction` (= `LocalServer.Dispatch`)
**synchronously**, so a local response fires OnBuyItemHandler (which hides the alert) *inside*
SendRequest — but `Inventory.BuyItem` then runs `AlertManager.ShowLoadingAlert()` right after,
leaving a stuck loading popup. `Patch_Inventory_BuyItem_ServerExchange` deletes exactly those
trailing three instructions (`ldnull; ldc.i4.s 30; call ShowLoadingAlert`), leaving `ret` after
`SendRequest`. The purchase is instant locally, so no loading alert is needed.

`Handlers.BuyItem` -> `SaveManager.BuyItemServer`: validates + deducts funds and persists to the
`offline_*` registry (identical to BuyOffline's proven path), then returns the bought item
serialized via `Wire.ItemDict` (code 175). The client's own `OnBuyItemHandler` re-creates the item
and grants it via `AccountState.AddGeneratedItems` **and** runs statistics + purchase-quest
completion + achievement checks that `BuyOffline` skipped. `ServerOperationMapper` assigns the
`List<Dictionary<byte,object>>` at code 175 straight into `BuyItemResponse.Items`; on
insufficient-funds/not-found the handler returns rc!=0 -> the game's own `OnBuyItemFail`. `WingsSlot.Confirm`
(wings shop) keeps `BuyOffline` (its body isn't a plain `BuyItemOp` round-trip). Headless: 0
exceptions; the actual purchase UI needs a windowed retest.

### Round 3c — server-exchange buy threw `InvalidCastException` (boxed-enum unbox) + trace logging

The Round-3b server-exchange looked right but **every** purchase failed at runtime. The windowed
log pinned it exactly:

```
[LocalServer] handler error for op=198 (BuyItem): System.InvalidCastException: Cannot cast from source type to destination type.
  at EEHOffline.Wire.ItemDict (System.Object invGameItem)
  at EEHOffline.SaveManager.BuyItemServer (...)
```

**Root cause:** `Wire.ItemDict` built the `[183]=Slot` field as `(byte)(int)GameTypes.ItemSlot(item)`.
`ItemSlot` returns the `slot` field via reflection — a **boxed `EquippedSlotType` enum** (type
`object`). In .NET a boxed enum can only be unboxed to its **exact** type; `(int)(object)boxedEnum`
throws `InvalidCastException`. Because `ItemDict` is the shared item encoder, this bug silently
broke `BuyItem` **and** every other item-returning handler (`FinishRaid`, `FinishTheDungeon` loot,
etc.) — it had simply never executed before, since no prior session returned a real item over the
wire. The air-crystal buy was the first call to reach it, so the handler threw, returned nothing,
op-198 fell through to "no handler (log-only)", and the client's `OnBuyItemHandler` never fired ->
no bought-item alert, no inventory grant.

**Fix:** `(byte)Convert.ToInt32(GameTypes.ItemSlot(item))` — `Convert.ToInt32` reads a boxed enum
through `IConvertible` (its underlying value), then narrow to the `byte` that
`ItemResponseData.Deserialize` hard-casts `[183]` to. Verified the exact wire types against the
DTO: `[185]=long uid`, `[184]=int TypeId`, `[183]=byte Slot`, `[182]=int Level`.

**Diagnostics added (per user request "make it more detailed logging wise"):**
- `LocalServer.Dispatch` now logs a `>> dispatch` line **before** the handler runs (so a mid-handler
  hang or a later freeze always has the last-entered op visible) plus a `<<` line with a compact
  `key=value(type)` dump of the response params.
- `LocalServer.Trace(tag)` (IL-prepended at method entry by `InjectTraceLogging`, run LAST in the
  patcher so no earlier body rewrite wipes it) emits `[trace] Type.Method | frame=N
  loadingAlertShown=B` at the entry of the alert (`ShowLoadingAlert`/`HideLoadingAlert`/`HideAlert`),
  Connection state-machine (`ConnectToRoom`/`FinisConnection`/`LeaveRoom`/`OnLeftRoom`/`OnJoinedRoom`/
  `Disconnect`/`ConnectToMaster`/`JoinOrCreateRoom`/`ShowReconnect`/`OnConnectedToMaster`/
  `OnDisconnectedFromPhoton`/`StartRecconectIfNeed`), level entry/finish (`BaseGameManager.Init`/
  `SubmitResults`/`SendResult`/`ReadFinishLevelResponce`/`FinishSyncServer`/`OnConnectFail`,
  `LevelProgress.MakeSerializedRequest`/`OnFinishLevelResponse`), all `StartConnectToRoom`/
  `StartConnectIfCan` overrides, and scene loads (`SceneLoader.LoadScene`/`Load`/
  `HideIfLoadingComplete`) + `HomeGameManager.Init`/`MapGameManager.Init`. Entry trace is
  stack-neutral (`ldstr`+void `call`) and never a branch target, so it cannot alter behavior.
  Headless confirms the full home-arrival chain (`StartConnectIfCan -> StartConnectToRoom ->
  ConnectToRoom -> HideAlert -> HideLoadingAlert -> HideIfLoadingComplete -> HomeGameManager.Init`,
  `loadingAlertShown=False` throughout) — so home arrival is clean and the stuck "Connecting to
  server" (#2) and the second-mission portal freeze (#3) live on the mission-specific path, which
  the next windowed mission-cycle capture will now pinpoint line-by-line.

### Round 3d — same boxed-enum bug in `HeroDict` (hero-switch crash) + "Connecting" popup traced

Windowed confirmation of Round-3c: the air-crystal buy **succeeded** (`[LocalServer] << op=198
(BuyItem) -> handled rc=0 resp={175=List}`), loot + inventory + equip all worked. Two issues remained:

**Hero-switch crash (fixed).** Selecting Aisha to change leader sends `HeroProfile` (op 174), whose
handler builds `Wire.HeroDict` — which had the **identical** boxed-enum unbox bug as `ItemDict`:
`[C_HeroType] = (byte)(int)GameTypes.HeroTypeOf(hero)`, and `HeroTypeOf` returns a boxed `HeroType`
enum. Log:
```
[LocalServer] !! handler error for op=174 (HeroProfile): System.InvalidCastException
  at EEHOffline.Wire.HeroDict (System.Object hero)
```
The throw meant no `HeroProfile` response fired, so the hero screen's loading alert hung (the
`loadingAlertShown=True` spans 79643->87894 and 111586->118549 in the trace) and the change-leader
confirm silently failed back to lobby. Fix: `(byte)Convert.ToInt32(GameTypes.HeroTypeOf(hero))` —
the *same* fix as `ItemDict`, whose success is now runtime-proven by the working buy. `HeroDict` had
never run before because `HeroesForParty` (op 170) returns empty friend/top-hero lists offline, so
`HeroProfile` was the first real hero encode. (`GetSkillLevel`->byte, `HeroExp`/`HeroId`->int/long
are genuine numeric reflections and were never affected.)

**"Connecting to server" popup (#2) — diagnosis narrowed, stack-trace armed.** The trace shows the
initial boot->home is clean (first `ShowLoadingAlert` in the whole log is at mission-finish, frame
61772). Post-mission the lobby shows a `ShowLoadingAlert` that sticks ~7000 frames (63224->70251)
until `OnDisconnectedFromPhoton -> StartRecconectIfNeed` clears it — i.e. a Photon
connect/disconnect cycle the fully-offline game shouldn't run (`Connection.ConnectToMaster` is
unpatched; `ConnectUsingSettings` is forced offline but the reconnect state machine still flaps
post-mission). `Connection.ConnectToMaster` never appears in the trace, so the alert's shower is a
different call. To pinpoint it without guess-patching the (working) mission/lobby flow,
`LocalServer.TraceStack` is now injected at `AlertManager.ShowLoadingAlert` entry — it dumps the
managed caller chain (`[trace-stack] AlertManager.ShowLoadingAlert | frame=N … <9 frames>`), so the
next capture names the exact method that raises the stuck popup. #2 is not yet fixed; the fix waits
on that caller identity.

### Round 3e — HeroProfile missing field, global popup suppression, party/leader persistence

Stack traces (Round 3d) named the popup callers: `OpenTavernButton.OnClick`, `UIProfile.Open`,
`PartyScreen.OnBuyConfirm`, and (lobby arrival) `MessageService.LoadNewsAndEvents` from
`BaseGameManager.Init`. Three concrete fixes:

**1. HeroProfile response was missing one non-optional field.** With `HeroDict` un-thrown (3d), the
handler returned rc=0, but the game rejected the response:
`HeroProfileResponse..ctor -> "Not optional value not found! Code = 182 Property = MaxHeroLevel"`.
Every other non-optional field was present; only code 182 (`MaxHeroLevel`, int) was missing, so the
response never reached `OnProfileInfo` -> the profile screen's loading alert hung -> **change-leader
couldn't complete**. Fix: `resp[182] = GameTypes.CurrentHeroLevel` (new robust helper wrapping
`AccountState.CurrentHeroLevel`, catch->1 so it can never re-introduce a throw).

**2. "Connecting to server" popup suppressed globally.** Offline, every op response is synchronous
through LocalServer, so the loading spinner is never functionally needed — it only sticks when a
flow shows it but its op has no handler, a rejected response, or a cached no-op path (news/events).
`Patch_AlertManager_SuppressLoadingAlert` no-ops both `ShowLoadingAlert` overloads. Verified safe:
`IsLoadingAlertShown()` has exactly one consumer (an escape-key gate at 113280) which merely becomes
slightly more responsive. `HideLoadingAlert`/`HideAlert` remain (harmless no-ops when nothing shown).
Scene-transition visuals are `SceneLoader`'s own UI, untouched.

**3. Leader + party now persist across the `Awake` hero recreation.** Root cause of both
"change-leader doesn't stick" and "party swap resets on mission entry": `BaseGameManager.Awake`
(offlineMode) recreates the 4 heroes with DEFAULT `partyIds` + re-runs `SetLeader((int)offlineHeroType)`
on EVERY scene load, wiping lobby choices when a mission loads. Fix mirrors the proven hero-Exp
persistence: `SaveManager.PersistPartyLeader()` saves `UserInfo.HeroId` + each hero's `partyIds` to
the registry (`offline_leader`, `offline_party_{id}_{0,1}`, sentinel `offline_party_saved`), hooked
at `OnHeroSelectionConfirm` (leader change) and `HeroData.ChangeParty` (party swap);
`SaveManager.RestorePartyLeader()` re-applies them via `ChangeParty` + `SetLeader` in the
`BaseGameManager.Awake` injection, right after `EnsureAccountIdentity` (SetLeader needs the identity
reconciled first). A `_partyRestoreInProgress` guard stops the `ChangeParty` persist-hook from
re-saving partial state mid-restore; the sentinel makes it a clean no-op on first boot. Persists
across full restart too. Headless: 0 exceptions/handler-errors; `RestorePartyLeader` no-ops safely
until the player first changes leader/party on this build.

### Round 3f — XP verified working (not a bug), clamp removed, leader-gate identified

Windowed log (session leader=0) confirmed popup-gone + party-swap-works. Two follow-ups:
`archer→wizard` swap round-tripped via `op=167 BuyHeroForParty` + `PersistPartyLeader: leader=0`;
leader change fired **no op at all**; and "XP not leveling" reported.

**XP is credited, persisted and round-tripped correctly — not a bug.** Added `SaveManager.LogHeroExp(tag)`
(reflection dump of each hero's `exp`/`FakeExp`/`Exp`/`Level`/leader), injected at exp-persist
(SendResult) and exp-restore (Awake). Headless boot reads the live registry:
`HeroExp(restore): leader=0 | h0(AxeMan) L7 exp=14106 | h1(SwordsMan) L4 exp=3736 | h2(Archer) L4 exp=3736 | h3(Mage) L1 exp=125`.
Four differentiated values, all `fake=0` (folded into `exp` by `set_Exp` on restore). Chain verified
sound: `ShowVictory→ShowTeleport→UpdateExp→AddExp` credits `FakeExp` (leader full, party `GetPartyExp`=30%)
before `SubmitResults`; `RollbackExp` is no-op'd so `FakeExp` survives; persist reads `Exp` after
`ReadFinishLevelResponce` (which never touches exp); Awake folds it in. Slow leveling is DESIGN: the
leader is already L7 (big per-level cost) and companions earn the game's intended 30% (Round-2 had
fixed an over-leveling bug that gave them ~30% of the MAX-level threshold per mission). The wizard's
125 exp is legitimately below the L2 threshold; dead companions earn 0 that mission (`!unit.IsDead` gate).

**`SanityClampPartyExp` REMOVED (neutered to a no-op).** Its "a party hero's Exp can never exceed the
leader's" invariant only held while the leader never changed. With leader/party swaps now supported, a
veteran hero demoted from leader legitimately outranks a fresh leader — the clamp would have ZEROED that
veteran's XP on the next scene load. The source bug it repaired (`AddExp GetPartyExp`) is already fixed,
so it was pure downside; now a no-op.

**Leader change failed because "knight" is gated, not broken.** `SelectHeroSection.OnConfirm →
ChooseHeroMenu.OnHeroSelectionConfirm` (the patched path) is the leader-change; its select button is
shown only when `selectedType.IsAvailable()` = not Duelist/Engineer/Pandaren AND `!HeroIsLocked` where
`HeroIsLocked = HeroHelper.HeroIsLocked && GetHeroIdByType == -1`. Offline only 4 heroes exist
(`Awake`: AxeMan/SwordsMan/Archer/Mage). Name map (`HeroType.GameType`): AxeMan="Warrior",
SwordsMan="Knight", Archer="Archer", Mage="Wizard" — so both "Warrior" and "Knight" ARE owned and
selectable; the attempt in the log only *viewed* a profile (`op=174`), never hit the carousel's Select.
A change among the 4 owned heroes now persists via `PersistPartyLeader`/`RestorePartyLeader`. Duelist/
Engineer/Pandaren remain unavailable offline (never created) — unlocking them is a separate feature.

### Round 3g — item persistence, profile leader-change, unlock heroes, 60% party XP, gem swap, area-clear flasks

Six changes this round. All boot-verified headless (0 exceptions); behavioral round-trips need windowed play.

**1. Purchased/looted items now persist across sessions (the #1 bug).** Root cause: `BaseGameManager.Awake`
does `AccountState.CommonItems = new List<>()` (wipes the shared pocket list where bought items land via
`AddItem`→`CommonItems.Add`) and recreates all heroes with only default gear — every scene load. Nothing
restored them, so a bought Air Crystal vanished on quit. `SaveManager.PersistInventory()` serializes
`CommonItems` + every hero's `Inventory.items` (equipped/hero-specific) to Keys strings
(`item=baseId,slot,level,uid`, mirroring `ItemResponseData` codes 184/183/182/185); `RestoreInventory()`
rebuilds them after the Awake recreation via `ItemResponseData.DeserializeToGameItems`. Persist hooked
after `AddGeneratedItems`/`EquipItem`/`UnequipItem`/`RemoveItem`; restore + a `BeginInventoryLoad()`
guard (`_inventoryReady` false at Awake entry, true after restore) prevent the default-gear `EquipItem`
calls during recreation from clobbering the save. uid counter advanced past restored uids. Loops over
`GetMyHeroes()` so premium heroes' gear persists too.

**2. Change-leader from a hero profile now works offline.** `UIProfile.ShowChangeHero()` routed to the
MainMenu ChooseLeader carousel, which never shows offline (`HeroTypeChosen==true` → home) → leader never
changed (log: profile `op=174` then a scene load back to `leader=0`). Replaced its body with
`SaveManager.ChangeLeaderToProfileHero(this.heroView)`: `GetHeroIdByType(heroView.Type)` → `SetLeader` →
`PersistPartyLeader` → reload HomeScene/Castle. Sets the *viewed* hero as leader directly.

**3. All heroes unlocked offline.** `CreateAllHeroesOffline()` (Awake, before restore) creates Pandaren=5/
Duelist=6/Engineer=7 (ids 4-6) via `CreateNewHero`; `EnumExtensions.IsAvailable` patched to drop the
Duelist/Engineer/Pandaren exclusion (rely on `!AccountState.HeroIsLocked`, false once created).
`HeroData.AddDefaultItem` null-guarded (their `DefaultWeapon/Armor` return 0 → `GetItem(0)==null` → NRE);
`GiveStarterGear` best-effort equips a type-matching weapon+armor from InvDatabase. NOTE: premium heroes'
deeper offline assets (mission unit/skills) are unverified — creation is boot-clean, in-mission play TBD.

**4. Companion leveling 30% → 60%.** `Common.Helpers.FinishLevelHelper.GetPartyExp` `ldc.r4 0.3f`→`0.6f`.

**5. Gem shop → local gold↔gem swap (50 gold = 1 gem).** `ResourcesShopItem.ButtonClicked` replaced with
`SaveManager.SwapResourcesForPackage(this)`: reads the package Funds (`ResourcesHelper.GetPackageFunds`;
scaled fallback if offline storage empty), does pure-local `Funds` math (crystal pack costs gold, gold
pack costs gems), `SetFunds`+`PersistFunds`, shows a confirm/insufficient alert. No IAP/server round-trip.

**6. Free +5 health + +5 mana flask per area cleared.** `GrantAreaClearPotions()` (Awake restore hook,
runs on home-arrival) checks `UserInfo.FinishedLevel` against area boundaries 6/14/23/32 (Forest/Desert/
Swamp/Winter) with a persistent per-boundary once-flag (`offline_areapot_N`) → `AddHealPotion(5)`+
`AddManaPotion(5)` exactly once per area. Potions persist natively (UserInfo is cached, not recreated).

### Round 3h — sky-island crash, premium hero rendering, quest rewards, robust inventory persist

Windowed play (log `log_backups/output_log_20260721_135802.txt`) surfaced five issues. All fixed; boot
re-verified headless (0 exceptions) with `RestorePartyLeader: leader=1` (the prior session's leader change
DID persist). Behavioral round-trips (Castle entry, premium selection, quest claim, buy→quit→relaunch)
need windowed play. Patched-method IL dumped and confirmed well-formed.

**1. Sky island (Skyrock/Castle) crash — FIXED.** `CastleGameManager : NetworkGameManager`;
`NetworkGameManager.InstantiateHero` used `PhotonNetwork.Instantiate(PrefabPath(type), …)` which returns
null offline (`Failed to Instantiate prefab: AxeMan. Client should be in a room`) → NRE in
`CreateHeroes`→`CreateHero`. Dungeons worked (local-instantiate manager); Castle didn't. Cloned
`BaseGameManager.InstantiateHero`'s body (local `Object.Instantiate(LoadPrefab(type), heroPosition,
identity)`) into the override, dropping Photon entirely.

**2. Premium heroes don't render (model + profile icon) / can't switch — FIXED.** They have NO 3D prefab
or icon/sprite in the offline build. `Inventory.CreateDoll(HeroView)` → `Instantiate(LoadPrefab(view.Type))`
NRE'd (`PartyScreen.SelectHero`→`HeroListItem.OnClick`) because `LoadPrefab("Pandaren"/"Duelist"/"Engineer")`
= null. Patched `BaseGameManager.PrefabPath` → `SaveManager.PrefabPathFor` mapping premium (5/6/7) onto a
base prefab name (AxeMan/SwordsMan/Archer); patched `EnumExtensions.IconSpriteName`/`SpriteName` to remap
the array index via `SaveManager.BaseHeroIndex` (5→0,6→1,7→2). Premium heroes now render, are selectable,
and play as base-hero look-alikes (the only offline option — real premium assets aren't in the build).

**3. Quest rewards can't be claimed — FIXED.** Local quests (op 153) work. Server quests (`CompleteQuest`
op 185, `TalkNpc` op 175) got an EMPTY item list from the local server; `DeserializeToGameItems(null)`
returns an empty (non-null) list, so the client's own `UIQuestDetails.OnCompleteQuest` fallback
`obj ?? quest.GetRewardItems()` never fired → nothing granted. Injected at `OnCompleteQuest` entry:
`obj = SaveManager.ResolveQuestReward(this.quest, obj)` — for a NON-local quest it returns the client's
`quest.GetRewardItems()` (so the original body shows the popup + grants items/potions/exp via
`AddGeneratedItems`) and credits currency (gold=-3000/crystal=-4000/teeth=-7000 pseudo-items that
`AddGeneratedItems` no-ops) straight to `UserInfo.Funds`+`SaveAll`. Local quests pass through untouched
(already credited via the response side-channel) to avoid double-crediting.

**4. Change leader — VERIFIED persisting.** The prior session's `ChangeLeaderToProfileHero: leader=1`
persisted; a fresh headless boot now logs `RestorePartyLeader: leader=1` and `HeroExp(restore): leader=1`.
The in-session "didn't work" was the scene reload ending mid-transition (log cut at asset-unload/Photon
disconnect). Data layer is correct; the reload applies it on next home load.

**5. Purchased/present items disappear AGAIN — FIXED (path-agnostic persist).** Round 3g hooked
`AddGeneratedItems`/`EquipItem`/etc., but the item-grant paths the player actually used
(MagicBox op 166, dungeon loot op 146, and `BuyOffline`'s direct `CommonItems.Add`) bypass those hooks or
fire while `_inventoryReady` is false — so `PersistInventory` never set `offline_inv_saved` (0 persist/restore
lines across ~8 boots). New primary mechanism: **persist the full in-memory inventory at `Awake` entry
(`BeginInventoryLoad` now calls `PersistInventory` before the wipe) — snapshots the outgoing scene's state,
which `RestoreInventory` reloads.** Plus: hooked `Inventory.AddItem` (universal add choke point), every
`*GameManager.OnApplicationPause` (quit/background), and an explicit `PersistInventory()` in `BuyOffline`.
A success log (`PersistInventory: saved …`) now makes persistence observable.

### Round 3i — Castle cutscene crash, change-leader reload bug, map drag speed, quest board

Windowed play (log `log_backups/output_log_20260726_083828.txt`) confirmed items persist and sky-island now
spawns the player. Four remaining issues; boot re-verified headless (0 exceptions), all hand-written IL dumped
and confirmed well-formed.

**1. Sky-island Ezriel cutscene — stuck (FIXED).** Log: `NullReferenceException at
CastleTeleportArrive+<StartCastleTutorial>c__Iterator30.MoveNext()`. The Castle intro tutorial coroutine
(the Ezriel angel dialogue) NREs offline on a fragile ref (NPC DialogTrigger / navMeshAgent / NickNamePanel),
leaving the player frozen (HUD hidden, dialog never completes). `CastleTeleportArrive.Do` only runs it when
`!TutorialScroll.IsTutorialPassed(Castle)`; patched `IsTutorialPassed` to return true for Castle (=3) so the
normal playable teleport path runs. The one-time intro is skipped; the raid is reachable.

**2. Change-leader button "unresponsive, needs relaunch" — root cause found (FIXED).** The change actually
persisted every click (`PersistPartyLeader: leader=1`), but the view never refreshed. Bug:
`ChangeLeaderToProfileHero` looked up `SceneLoader.LoadScene` as a **1-arg** method
(`new Type[]{typeof(string)}`), but the real signature is `LoadScene(string, bool=true)` — 2 args — so
`GetMethod` returned null and the reload was silently skipped (only `SetLeader`+persist ran; the new leader
showed only after a relaunch re-applied it via `RestorePartyLeader`). Fixed the reflection to the
`(string,bool)` signature (+ `Application.LoadLevel` fallback) so clicking now reloads home and shows the new
leader immediately.

**3. Map/level-selector drag too slow (FIXED).** Patched `UIDraggableCamera.Drag`: after
`Vector2 vector = Vector2.Scale(delta, -scale)`, multiply the result by `2.5f` (`* op_Multiply(Vector2,float)`).
The `scale` field is serialized in the prefab (unreliable to patch), so scaling the computed vector is the
reliable code-side point; momentum derives from the same vector, so flick speed scales too. ~2.5× faster.

**4. Quests don't show (PARTIALLY FIXED + documented limitation).** Not a UI bug: `AccountState.ServerQuests`
(daily/story/level quests) is NEVER seeded offline — the UserInfo op that fills it is IL-patched out, and those
quests have **no client-side definition table** (purely server-authoritative). Only the 19 client-defined LOCAL
(onboarding) quests have data, via `AccountState.UpdateLocalQuests()`, which nothing calls at boot → empty board.
Added `SaveManager.PopulateLocalQuests()` to the Awake restore hook so available local quests appear + are
claimable (verified: `PopulateLocalQuests: refreshed local quest list`, no error). **Limitation:** daily/story/
level quests can't be shown offline without fabricating server content; only local/onboarding quests appear.






### Round 3j — quest claim, left-click roll, map drag (real component), solo raids, castle→map portal

Windowed play (log `log_backups/output_log_20260726_141928.txt`) surfaced five gameplay issues in
skyrock (Castle) and the level map. Boot re-verified headless (0 exceptions); all hand-written IL dumped and
confirmed well-formed.

**1. Quest reward can't be claimed — FIXED (root cause found).** Log: `handler error for op=153
(ChangeLocalQuest): TargetParameterCountException`. `Handlers.ChangeLocalQuest` (status=2 Reward) resolved
`LocalQuest.GetReward` via `Reflect.Method(t,"GetReward")`, which (C# picks the `int argCount=-1` overload over
params-expanded) returned the *first* `GetReward` — the 0-arg instance override — then `.Invoke(…, {localQuestId})`
(1 arg) threw, failing the whole op → no reward, quest never closed (only a click SFX). Fixed to resolve the
static 1-arg overload: `Reflect.Method(localQuestT, "GetReward", localQuestsT)`. Gold/crystal then credit via
`CreditIntoResponse` (side-channel + live `UserInfo.Funds` + persist).

**2. Left-click move causes a dodge-ROLL — FIXED.** `HeroControl.HandleTouch`: left-click sets
`flag2 = enableDoubleTap && DoubleClickRecognission.RegisterClick(pos)`, and `flag2 → ProcessDoubleClick →
Evasion` (roll). Rapid click-to-move registers consecutive clicks as a double-click → roll. Right-click sets
`flag2 = enableDoubleTap` directly (no `RegisterClick`). Patched `DoubleClickRecognission.RegisterClick` (nested
in `Hero`) to `return false` → left-click never doubles → never rolls; right-click still rolls.

**3. Map drag still too slow — FIXED (was patching the wrong component).** The level/world map
(`MapController`) is panned by **`FollowFinger.Update`** (confirmed: `LevelFlag.dragScript` is a `FollowFinger`),
NOT `UIDraggableCamera` — so Round 3i's `UIDraggableCamera` ×2.5 patch never touched the map (now reverted).
`FollowFinger` does `pos -= delta * speed(3.5) * Time.deltaTime`; `GetAxis` is already a per-frame delta, so the
extra `* Time.deltaTime` makes each frame's move framerate-tiny. Patched `Update` to multiply the movement by 8
right before the subtraction (clamps intact) → ~8× faster pan.

**4. Can't join raids ("not enough players") — FIXED for solo entry.** `RaidTeleportManager` gathers players
onto spots; `AddNewPlayer` only teleports when `isMasterClient && IsAllReady`, and `IsAllReady` requires EVERY
spot filled — solo (1 player) is never ready. Patched `IsAllReady → PlayersCount > 0` and `IsPlayerAtSpot →
createRoom=true; return true` so the lone (master) client starts the raid and creates the room. **Unverifiable
headlessly:** raid *combat* (Photon master-client wave spawning / RPC teleport into the arena scene) needs a
live playthrough; entry-gate is fixed but combat may surface follow-ups.

**5. Skyrock portal doesn't open the level map — best-effort FIX (needs playtest).** The Castle→map exit has no
clean single C# path (PlayMaker-FSM-driven, not in decompiled source). `BaseGameManager.LeaveLevel` sends
`isCastle` exits via `Connection.LeaveRoom(LoadMainMenu)`, whose callback defers to a master-server reconnect
that never happens offline → animation plays, navigation never fires. Prepended `LeaveLevel`: `if
(AccountState.isCastle) { SceneLoader.LoadScene("MapScene", true); return; }` — direct load, bypassing the
hang-prone `LeaveRoom`, targeting the map. If the portal invokes a path other than `LeaveLevel`, needs the
user's log to pinpoint the actual trigger.

### Round 3k — skyrock portal (real path), solo raids end-to-end, resource-shop coin/gem amounts

Windowed play (log `log_backups/output_log_20260726_185056.txt`) confirmed the quest claim now works
(`op=153 ChangeLocalQuest -> handled rc=0`, 0 real exceptions), but the portal and raids were still broken,
plus a resource-shop request. Root-caused all three with parallel decompiled-source recon; boot re-verified
headless (0 exceptions); all 7 hand-written IL patches dumped and confirmed well-formed. Note: the Round 3j
`LeaveLevel` isCastle→MapScene patch never fired — `LeaveLevel` is never called by the walk-in portal.

**1. Skyrock portal doesn't open the map — FIXED (real path found).** The Castle walk-in exit portal is
`CastleTeleport.DoTeleport` (decompiled 27064), which calls `Connection.LeaveRoom(LoadMap)` (`LoadMap` →
`SceneLoader.LoadScene("MapScene")`). `Connection.LeaveRoom(onLeave)` (108828) stashes the callback in
`_onLeftRoom` then calls `PhotonNetwork.LeaveRoom()`; offline, `OnLeftRoom` only re-parks the callback into
`_onConnectToMaster` (which fires just once per process, on the first offlineMode transition) — so the callback
never runs and the map never loads. The working Home portal uses base `Teleport.DoTeleport` → `LoadScene`
directly. Fix: patched `Connection.LeaveRoom` to invoke `onLeave()` immediately (dropping the dead Photon
round-trip). Only raid-exit and castle-exit use `LeaveRoom`; normal level exits load directly, so scope is safe.
This also fixes the raid EXIT (`LeaveLevel` isRaid → `LeaveRoom(LoadCastle)`).

**2. Solo raids don't work — FIXED (entry + intro), rewards already wired.** Entry: stepping on a raid spot →
`RequestAddNewPlayer` → `AddNewPlayer` RPC (fires locally offline; the Round 3j `IsAllReady=>PlayersCount>0` +
`IsPlayerAtSpot=>true` patches make it pass solo) → `TeleportPlayersTo* → StartLeadTeleport` (27889) →
`Connection.LeaveAndCreateNewRoom(roomName, LoadScene(raidScene), …)`. That method (108697, whose ONLY caller
is raid teleport) sets `_onConnectToMaster=JoinOrCreateRoom` then `LeaveRoom(null)`; offline the master-reconnect
handoff never fires again, so `JoinOrCreateRoom` (and the scene load) never runs — the player just leaves the
Castle's local room and nothing happens (no error). Fix: patched `LeaveAndCreateNewRoom` to call
`JoinOrCreateRoom()` directly after `LeaveRoom(null)` — it recreates the offline room (also fixing
`Init`'s `PhotonNetwork.room.playerCount` NRE) and its `OnJoinedRoom → SyncInfoWithServer → FinisConnection`
chain fires `_onComplete = LoadScene(raidScene)`. Mirrors how `ConnectToRoom` already works offline.
Intro/spawn: each raid scene's `PerformIntro` waits ~30s for `CanBeStart()` (`CountPlayers <= room.playerCount`,
never true solo) then spawns anyway; patched `DarkTowerRaidGameManager.CanBeStart` and
`BossRaidGameManager.CanBeStart` to `true` so the scripted ~10s intro (WaitForSeconds 5+0.5+5) runs then the
spawner starts — i.e. a ~10s grace then spawn with your own team. `NazgulArenaGameManager.OnFightAreaEntered`
gated on `PlayersInArea >= playerCount` with NO timeout (solo hang forever); rewrote it to start the intro on
area-enter (guarded by `introStarted`), dropping the count gate. Rewards: verified — raid victory
(`OnFinishFloor → ShowVictory → SubmitResults → SendResult → FinishRaidOp`) maps to op `FinishRaid`, handled
offline by `Handlers.Progression.FinishRaid` → `CreditIntoResponse` (gold/crystal/teeth credited + persisted).
`CountPlayers` is only read by the (now-bypassed) `CanBeStart` gates, not mob scaling, so solo difficulty is
normal. **Unverifiable headlessly** (needs a live raid): actual combat/wave spawning, Dragon raid specifics,
and Dark-Tower bag-item drops (the offline `FinishRaid` handler returns an empty item list — gold/crystal
register, but bag loot items do not; pre-existing gap).

**3. Resource shop: show coin/gem amounts, coin packages = 500/1000/4000/8000/16000.** The shop's Buy button
is already a local gold↔gem swap (`SaveManager.SwapResourcesForPackage`). Amounts are asset-driven (baked in
`.assets`, not IL-patchable), so made `SaveManager` the single source of truth: `ResolvePkg` forces gold
packages to `{500,1000,4000,8000,16000,32000}` (the 6th gold slot extended to 32000 since the user gave 5
values for 6 slots) and keeps gem amounts asset-driven; both the grant and the labels read it. The price label
showed a leftover dollar string (`IAPProductInfo.PriceText`) and the description showed an asset `"$<amount>"`.
The swap rate is **1 gem = 50 coins** (`SaveManager.GemToGold`); a coin package costs `ceil(coins/50)` gems, a
gem package costs `gems×50` coins. Patched the two labels to complement each other: `SetProductInfo`
(description) → `PackageAmountText` = what you RECEIVE ("500 Gold"); `SetProduct` (price, replacing dollars) →
`PackageCostText` = the coins/gems NEEDED for the exchange at that rate ("10 Gems"). Both match
`SwapResourcesForPackage`'s actual grant/charge. **Needs playtest**: open the shop to confirm the labels render.

### Round 3l — chest grants, revive gems persist, ×3 replay exp, solo-raid teleport, raid intro 10s→5s, premium sets bought with gems

User report after the Round 3k playtest surfaced eight issues; all fixed via helper + hand-written IL (build
re-verified: both projects compile, patcher applied all 8 patches, patched `Assembly-CSharp` loads into the
Unity domain with 0 exceptions, all 8 injected method bodies dumped and confirmed stack-balanced, and an
`EEHOffline.dll` export cross-check confirms every referenced helper method resolves — no runtime
`MissingMethodException`). **Needs a windowed playtest** for the interactive behaviours (headless can't drive
Unity 4.6 past the splash in this environment).

**1. Chest purchases granted nothing — FIXED.** Buying a Gear/Gem chest from Ironborn returned the chest
*pseudo-item* itself (`BuyItemServer` echoed the bought `BaseItemType`), which the client's `OnBuyItemHandler`
adds to inventory as a non-displayable stub, so no gear ever appeared. `SaveManager.BuyItemServer` now detects
when the bought item's `slot` is `GearChest`/`GemChest` (via `InvDatabase` lookup) and, instead of echoing the
chest, maps it to its `ChestItemType` (`ItemHelper.Convert`) and picks a **random** item from that chest's
storage pool (`ChestGRSI.Items`), granting real gear at its default craft level. Deterministic per-open via a
static `System.Random`.

**2. Revive gems came back at the lobby — FIXED.** `LevelProgress.UseRevive` only bumped the cosmetic
`PaidForRevive` counter; `UserInfo.Funds.Crystal` was never actually reduced or persisted, so spent gems
reappeared on return to Home. Injected `SaveManager.PayReviveFor(this)` after the paid-path `ReviveCount++`
(the free-revive path returns earlier, so it's never charged) — it deducts the incremental revive cost
(`3·2^(rc-1)` crystal) from real Funds and persists. Also rewrote `LevelProgress.GetLocalCrystal` to return the
real persisted balance (`LocalCrystalReal`) instead of `Funds.Crystal − PaidForRevive`, which would now
double-subtract.

**3. Solo raid stuck in the prep circle — FIXED.** The teleport chain
(`RequestAddNewPlayer → AddNewPlayer RPC → TeleportPlayersToXxx`) is all `photonView.RPC(PhotonTargets.All)`,
which only loops back locally when `PhotonNetwork.offlineMode` is true. In normal-player mode the Castle hub is
*not* offline, so every RPC is dropped and the player never leaves the spot. Injected
`SaveManager.EnsureRaidOffline()` at the entry of `RequestAddNewPlayer`: it flips `PhotonNetwork.offlineMode`
on (reflection; no-op if already offline, refuses if `connected`) so the whole RPC chain executes locally and
the Round 3k `LeaveAndCreateNewRoom` fix loads the raid scene.

**4. Repeated missions gave almost no exp — FIXED.** `FinishLevelHelper.GetFullExp` scales exp down by mob
level as the hero out-levels a mission, so replays felt worthless. Injected
`return RepeatExpBonus(num, isFirstTime)` before the final `ret` — ×3 exp on replays (`isFirstTime==false`),
first clears unchanged.

**5&6. Dollar purchases → gems (premium sets + IAP path).** `AccountState.PurchasesEnabled` defaults **true**
(`Keys.GetBool("EnableIAP", true)`), so offline `PurchasesTool.BuyProduct` routes to dead Steam
(`SteamHelper.Instance.StartBuyItem`). Forcing `PurchasesEnabled=false` was rejected because
`InitItems` (the gem-shop product list) early-returns when it's false, which would blank the shop. Instead
patched the SET popup directly: `PremiumPackage.OnBuy`'s paid branch strips `BuyProduct`'s 4 args (4×`pop`) and
reroutes to `SaveManager.BuyPackageWithGems(currentPack)` — converts the pack's USD price to a gem cost
(~20 gems/$, min 10; Fiery Set $4.99 → 100 gems), deducts gems, grants `UIPack.gameItems` via
`AccountState.AddGeneratedItems`, persists, marks the promo consumed, and closes the popup. The gift branch
(free `CompleteQuestOp`) is untouched. `PremiumPackage.SetPackage`'s tail now calls
`SaveManager.SetPackagePriceLabel(this)` to overwrite the dollar string with the gem cost (skipped for gifts).
The `BuyResources` op handler (Handlers.Economy) remains as a correct server-side fallback for any IAP that
reaches `BuyResourcesOp` (it grants the promotion's `ItemIds` and deducts gems). The gold↔gem resource shop
was already gem/gold-priced (Round 3k).

**7. Raid intro too long — FIXED (10.5s → ~5.5s).** `DarkTowerRaidGameManager`/`BossRaidGameManager`
`PerformIntro` iterators had multiple `WaitForSeconds(5f)` waits around the (now-skipped) `CanBeStart` poll
loop. Patched every `ldc.r4 5` in their `MoveNext` to `2.5` (2 waits in DarkTower, 3 in Boss), halving the
scripted intro to roughly the ~5s the user asked for. Nazgul's intro (different timings) left as-is.

**8. Claimed quests reopened on restart — FIXED.** `Account.LocalQuestStatus` is a 64-bit mask (21 quests ×
3 states, bits 0–62) but was persisted as `int32`, truncating all Completed (bits 32–41) and Rewarded
(bits 42–62) state — so on reload only Accepted survived and quests reopened. `GameTypes.PersistQuestMask`
now stores the full mask as two int keys (`offline_LocalQuestStatus_lo/_hi`), the progression `ChangeLocalQuest`
handler persists the full 64-bit value, and `SaveManager.RestoreQuestMask` (injected into the boot chain before
`PopulateLocalQuests`) recombines them into `UserInfo.LocalQuestStatus` so Completed/Rewarded survive restart.

**Known caveats (unchanged/pre-existing):** raid bag-loot *items* still don't grant offline (`FinishRaid`
returns empty item list — gold/crystal do register); chest grants one random pool item (server's exact
count/quality curve is unknown); gem-per-dollar rate (20:1) is an estimate. Please playtest and send
`epic_Data/output_log.txt`.

### Round 3m — dead party members get exp, Guild Peaks (not shippable), solo-raid spawner (offline room)

Three requests. All fixed via helper + hand-written IL where applicable (build re-verified: both projects
compile, patcher applied every patch, patched `Assembly-CSharp` loads into the Unity domain with 0
type-load/IL/missing-method exceptions, all edits IL-dumped + confirmed, `EEHOffline.dll` export cross-check
green). **Needs a windowed playtest** for the interactive behaviours.

**1. Dead party members were denied mission exp — FIXED.** `AccountState.AddExp`'s party loop was
`if (item is HeroData hd && !Hero.party[data.GetBuddyIndex(hd.Id)].unit.IsDead)` — a buddy whose unit died
during the level got no exp. Patched the IL: replaced the `BaseUnit.get_IsDead()` call with `pop; ldc.i4.0`
(always "not dead"), so the `brfalse` into the exp body is always taken and every `HeroData` party member is
credited regardless of death. The `Hero.party[..]` slot exists for dead members (the original code already
dereferences it), so dropping the receiver is safe.

**2. Guild Peaks access — NOT POSSIBLE (scene not in the build).** The map (`level8`) carries the Guild
*flag/sign* (`GuildSign`, target `sceneName = "GuildScene"`, `SpecialLocations` Guild config, RequiredLevel 6),
which is why clicking it shows "Coming Soon". But `mainData`'s build scene list contains **no GuildScene**
(scenes present: Intro, Loading, MainMenu, Tutorial, HomeScene, Castle, BrokenCastle, LevelInfiniteTower,
MapScene, DarkTowerRaid, BossRaid.Desert/Forest/Swamp, SingleArena, and the numbered levels). `SceneLoader`
uses `Application.LoadLevelAsync(sceneName)`, which throws "not added to build settings" for a scene that isn't
shipped — so replacing the "Coming Soon" button with an "Enter" button would just hang the game on the Loading
screen. Per the "if available in assets and code, if not, no need" gate, **the feature was cut from this build
and cannot be enabled** without the missing scene asset. No patch made.

**3. Solo raid spawner doesn't work in skyrock — FIXED (root cause: no offline room).** The entire raid spawn
chain is Photon-gated and only runs when the client is *in a room*: `DarkTowerSpawner.StartSpawnRPC` needs
`isMasterClient` + a `PhotonTargets.All` RPC (`BattleInfo`) that must loop back locally; `SpawnWave` gates each
wave on `isMasterClient`; and `StartSpawnWave` spawns mobs via `PhotonNetwork.InstantiateSceneObject`. Tracing
`PhotonNetwork`: `connected`, `isMasterClient`, and RPC-loopback are all true offline **only if
`offlineMode == true`**, and `connectionStateDetailed == PeerState.Joined` (⇒ `inRoom == true`, which
`InstantiateSceneObject` requires or it returns null with "Client should be in a room") holds **only if
`offlineMode == true` AND `offlineModeRoom != null`**. In the raid scene there was no offline room, so
`InstantiateSceneObject` no-op'd (no mobs) and `Init` risked an NRE on `PhotonNetwork.room.playerCount`. This is
the same class of failure the Round-3 `InstantiateHero` bypass worked around. Fix: new helper
`SaveManager.EnsureRaidOfflineRoom()` sets the offline flag and, if there's no room, replicates
`EnterOfflineRoom`'s core (`new Room(name, RoomOptions)` into the private `offlineModeRoom`, `masterClientIdField
= 1`, `networkingPeer.ChangeLocalID(1)`) **without** its `SendMonoMessage` callbacks (no re-entrancy). Injected
at the first instruction of `DarkTowerRaidGameManager`/`BossRaidGameManager`/`NazgulArenaGameManager.Init`
(before the room deref), so every raid scene has a valid local room ⇒ native offline spawning works end-to-end
(mobs, master-client gates, floor transitions). Also supersedes the reason for the raid-teleport RPC fragility.
**Needs playtest**: enter the skyrock raid and confirm mobs spawn and can be fought.

**Known caveats:** raid bag-loot *items* still don't grant offline (pre-existing; gold/crystal register);
combat balance / wave counts for solo raids are the game's own values (unchanged). Please playtest and send
`epic_Data/output_log.txt`.

### Round 2 (windowed log confirmed the round-1 theory was incomplete)

The round-1 `InvDatabase.Instance` price sync **worked** — the windowed `output_log.txt` shows
`[OfflinePatch] LogInvDatabaseSync: synced 622 items. Sample: [id=1 name=Rusty Sword price=[Funds:
Gold=50...]]` with real non-zero prices, and the enhanced `BuyOffline` logging proved **both
purchases fully succeeded at the data layer**: `found baseItem id=35 name=Ancient Rage`,
`price=150g`, `funds 259g -> 109g`, `VERIFY registered=True itemsInInventoryNow=3`, and again for
item 134 (Air Crystal) `109g -> 9g`, `registered=True itemsInInventoryNow=4`. So "purchases don't
work / nothing in inventory" was **never a purchase or price bug** — it was that the **inventory
UI itself crashes**, so the (correctly bought, funds-deducted, in-memory-registered) items never
render.

**Root cause — inventory-screen NRE cascade.** `InvGameItem.CompareTo` (the `IComparer` used by
EVERY `items.Sort()` in `UIInventory.OpenInventory` AND `UIInventory.Filter`) opens with
`int num = (int)Hero.instance.heroView.Type;` **unconditionally**, and only *afterwards* does
`if (UIInventory.Instance != null) num = UIInventory.Instance.currentHeroType;`. On any screen
where `Hero.instance` is null/destroyed (shop, chest-items list, the post-purchase "item bought"
popup that opens a `UIInventory`), that first line throws `NullReferenceException` → `Sort` throws
→ `OpenInventory`/`Filter` abort half-initialized → a cascade of downstream NREs
(`GenericSlotContainer.ClearSlots`, `EquipmentSlot.RemoveItem`) leaves the whole inventory UI
dead. Confirmed in the windowed log: ~14 stacked `UIInventory.OpenInventory at UIInventory.Awake`
+ `GenericSlotContainer.ClearSlots at UIInventory.Filter` NREs, each firing right after a
successful `BuyOffline`.
**Fix** (`Patch_InvGameItem_CompareTo_SafeSort`): replace ONLY that first unconditional
3-instruction load (`ldsfld Hero::instance; ldfld heroView; callvirt get_Type`) with a single call
to `SaveManager.SafeSortHeroType()` — null-safe (prefers `UIInventory.Instance.currentHeroType`,
else `Hero.instance.heroView.Type`, else 0; Unity-fake-null aware). The game's own subsequent
`UIInventory.Instance` override is left intact. That load is also a branch target (the `obj is
InvGameItem` check's `brtrue` lands on it), so the branch operand is explicitly repointed to the
new call. IL-verified (109→107 instrs, `brtrue -> call SafeSortHeroType`, override chain intact),
headless-clean (0 exceptions). Fixes reported issues #1 (post-buy screen) and #3 (empty inventory).

**Still open — "failed to switch main playable character" (#2).** Traced: the in-game leader
switch routes through the **patched** `ChooseHeroMenu.OnHeroSelectionConfirm` (local `SetLeader` +
callback) → `OnHeroSelectionComplete(true)` → `OnPlayClick()` (reloads Home with the new leader) —
so `SetLeader` does run (no `ChangeHero`/op=200 in the log, as expected for the local path). The
only switch-adjacent errors are cosmetic coroutine NREs on home arrival —
`HomeTeleportArrive.StartMyBuddiesBackDialog` (`hiredBuddies[i].unit.ForcePosition(
buddyTavernTransforms[i]...)`, a tavern-hire "buddies return" greeting, gated on
`singlePlayerFinished && Hero.HiredBuddies().Count > 0`) and `Teleport.DoTeleport` — which also
fire on *normal* home arrivals and are logged-but-non-fatal. Not blind-patched: they may be purely
cosmetic, and guarding them wrong risks breaking working party visuals. Needs the user's specific
repro (stuck screen? wrong hero shown? hard crash?) + a fresh log to resolve safely.

### Round 1

**"Merchant purchases show no price / item doesn't appear after buying."**
`InvBaseItem.BuyPrice` is a **lazily-cached** property: `_buyPrice ?? (_buyPrice =
ItemHelper.BuyPrice(...))`. The real price data only exists after `InvDatabase.
GetItemInfoWithStorage()` runs (pulls Gold/Crystal/Teeth from the offline Storage tables into
each item). The only place this ran was `Connection.FinisConnection()` — patched in a prior
session, but that method fires "after every offline room join", a different, later, and
independently-timed event from Unity's scene-hierarchy `Awake()` order. Any shop UI whose
`Awake()`/`ShowX()` reads `.BuyPrice` before that room-join completes **permanently** caches a
stale/zero price for that `InvBaseItem` instance (`_buyPrice` never recomputes once set) — and
because Unity's `Awake()` order across a scene is effectively arbitrary, this explains why the
bug hit some merchants and not others rather than every shop uniformly. **Fix**: sync inside
`InvDatabase.Instance`'s getter itself, immediately after the singleton is created — since
obtaining that singleton is a hard prerequisite for any code path to read `.GetItem(id).BuyPrice`
at all, this closes the race window completely (`Patch_InvDatabase_Instance_SyncPrices`).
Verified live: headless log now shows `[OfflinePatch] LogInvDatabaseSync: synced 622 items.
Sample: [id=1 name=Rusty Sword price=[Funds: Gold=50, ...]] ...` — real, non-zero prices,
firing very early in boot (before `SkipTutorial`), with 0 exceptions. `SaveManager.BuyOffline`
(the single choke point every merchant path — `Inventory.BuyItem`, `WingsSlot.Confirm`,
`ChestSlot.Confirm`, `ShopSlot.Confirm`'s non-tutorial branch — already funnels through) also
got much more granular step-by-step logging (item lookup, price components, funds before/after,
a post-`AddGeneratedItems` verification that the item is actually visible in inventory with an
automatic `CommonItems` fallback if not, and callback-fired confirmation) so if a *different*
root cause is still in play for a specific merchant, the exact failure point will be obvious in
the next `output_log.txt`.

**"Diamonds (crystals) from random chests in the lobby don't register."**
Read `DiamondController.PickUpLoot()` directly: the "magic box" pickup (as opposed to regular
combat crystal drops, which use a different, already-working `InfoGameManager.LootCrystals`
path) does exactly two things client-side — shows a cosmetic "+1 Crystal" floating text, and
increments `AccountState.UserInfo.MagicBoxPickedUpCrystals`, which is a **daily pickup-count
cooldown gate** (capped at 12/day), *not* the currency balance. The actual crystal credit was
always meant to come from the server's `MagicBoxResponse` via the `ChangePropertiesDTO`
side-channel (`ChangeCrystal`) — which P0's log-only `Dispatch`, and this session's earlier
(incorrect, since corrected) assumption that "the client already grants it locally", never sent.
**Fix**: `Handlers.MagicBox` now credits `MagicBoxHelper.GetCount(BaseItemType.Crystals, _)` —
verified by reading its body to be a hardcoded `1`, reflected (not retyped) for consistency, with
that exact verified constant as an explicit fallback if the reflection lookup ever fails, so this
can't silently regress to granting nothing again.

## 10. Per-op coverage (all 75 `CustomOperationCode` values)

**Real handler (51 ops)** — economy: `SellItem BuyResources StartBuyResources UpgradeSkill Revive
MagicBox UnlockHero ChangeHero ExtendItem UseItem UpdateInventory`; progression: `FinishRaid
FinishTheDungeon FinishSingleArena FinishTowerLevel EnterTheTower`; quests: `ChangeLocalQuest AcceptQuest
CompleteQuest CancelQuest TalkNpc QuestList ChangeName HeroProfile`; honest social/multiplayer
stubs: `BuyHeroForParty StartSingleArena GetSingleArenaHeroes SetHeroForDefenderArena
RelationList ChangeRelation OnlineFriends UpdateFBFrieds SendMessage RatingList HeroesForParty
GetRecommendedCastle CastleLevelInfo SocialShare Achievements UploadClientLog Fyber
FyberTransaction GameEventList GameEventInfoList GameEventReward ChangeLanguage
UpdateBaseItems Cheat ConnectAuth DisConnectAuth SyncStorage`.

**Deferred for safety, unimplemented (1 op)**: `UnlockTheDungeon` — see §9.
`FinishTowerLevel` was subsequently completed once its `TowerInfo` packing format was located
(`FinishTowerLevelHelper.ParseTowerInfo`: `towerInfo = score*1000 + towerLevel`) — 51 ops now handled.

**Not implemented — confirmed dead call sites, already fully bypassed by an existing IL patch
that replaces the ENTIRE calling method before it ever reaches `RequestAction` (8 ops)**:
`BuyItem` (`Inventory.BuyItem`/`WingsSlot.Confirm`, replaced by `Merchant_OfflineBuy`),
`FinishLevel` (`BaseGameManager.SendResult`/`LevelProgress.MakeSerializedRequest`, both
neutralized), `UserInfo`/`UserHeroes`/`GetClientData`/`UpdateClientData`/`SyncStorage`'s OTHER
call site/`Registrate`/`Authenticate` (all gated behind `Connection.SyncUserInfoIfNeed`/
`SyncStorageIfNeed`/`SyncClientDataIfNeed`, all patched to `ret false`, and
`Connection.SyncInfoWithServer`, patched to skip straight to `FinisConnection()`). Verified by
reading each call site's containing method name and cross-checking it against the patcher's
`Main()` list — not a guess.

**Not implemented — raw Photon room/lobby primitives (15 ops), already neutralized by the
offline-mode patches (`PhotonNetwork.ConnectUsingSettings` IL surgery, `Connection.ConnectToRoom`
full rewrite, etc.), out of scope for a per-operation local server**: `Join Leave RaiseEvent
SetProperties GetProperties Ping ChangeGroups JoinLobby LeaveLobby CreateGame JoinGame
JoinRandomGame DebugGame FiendFriends JoinRecommendCastleGame`.
```
