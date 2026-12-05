# Game State Model — Decompiled Assembly-CSharp Reference

> Source: `decompiled/AssemblyCSharp/Assembly-CSharp.decompiled.cs` (157,614 lines)  
> All member visibility is `public` unless marked `private`/`internal`. Reflection from an external assembly (EEHOffline.dll) requires `BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance` for non-public members.

---

## 1. `AccountState` (static class)

**Namespace:** (global)  
**Line:** 103728–104527

### Fields (static)

| Name | Type | Access | Notes |
|------|------|--------|-------|
| `TotalMissionCount` | `const int` | public | = 33 |
| `heroes` | `Dictionary<long, HeroView>` | **private** | Backing store for all hero views. **Reflection required.** |
| `newLevelFinish` | `bool` | public | |
| `isNetwork` | `bool` | public | |
| `isPromotionAvailable` | `bool` | public | |
| `promotionDuration` | `int` | public | |
| `promotionEndTime` | `int` | public | |
| `isDailyBonusAvailable` | `bool` | public | |
| `dailyBonusQuest` | `DailyBonusQuestModel` | public | |
| `tavernBonusQuestId` | `long` | public | |
| `EnabledSoloMode` | `bool` | public | |
| `_progress` | `AccountProgress` | **private** | Backing field for `Progress`. **Reflection required.** |
| `localSettings` | `LocalSettings` | **private** | **Reflection required.** |
| `ServerQuests` | `List<BaseQuest>` | public | Server-authoritative quests. |
| `localQuests` | `List<BaseQuest>` | **private** | Backing for local quests. **Reflection required.** |
| `_randomSeed` | `ObscuredByte` | **private** | Backing for `RandomSeed`. **Reflection required.** |
| `_token` | `string` | **private** | Device token. **Reflection required.** |
| `UserInfo` | `UserInfo` | public | Current account identity & funds. |
| `singlePlayerFinished` | `bool` | public | |
| `partyDefenders` | `List<long>` | **private** | Castle defense party hero IDs. **Reflection required.** |
| `CommonItems` | `List<InvGameItem>` | public | Shared stash (potions, crafting mats, etc.). |

### Properties (static)

| Name | Type | Access | Description |
|------|------|--------|-------------|
| `RandomSeed` | `byte` | public get/set | Obscured random seed for deterministic rolls. |
| `Quests` | `IEnumerable<BaseQuest>` | public get | Concatenates `ServerQuests` + `localQuests`. |
| `CurrentPlatform` | `DevicePlatformType` | public get | Maps `Application.platform` to enum. |
| `DontShowToday` | `int` | public get/set | PlayerPrefs-backed. |
| `PurchasesEnabled` | `bool` | public get/set | PlayerPrefs-backed IAP toggle. |
| `NewsUpdateDate` | `int` | public get/set | PlayerPrefs-backed. |
| `DeviceToken` | `string` | public get/set | Generates GUID token on first get. |
| `GetDeviceID` | `string` | public get | Always returns `null` (stub). |
| `LastMissionFightResult` | `FightResult` | public get/set | |
| `CurrentHero` | `HeroView` | public get | Looks up `heroes[UserInfo.HeroId]`; logs error & returns fallback if missing. **Read-only.** |
| `IsCastleOff` | `bool` | public get/set | |
| `Progress` | `AccountProgress` | public get | Lazy-instantiates `_progress`. |
| `LocalSettings` | `LocalSettings` | public get | Returns `localSettings`. |
| `GemsAmount` | `int` | public get | Counts gems in `CurrentHero.HeroInventory.Items`. |
| `MaxCharacterLevel` | `int` | public get | Max level among heroes owned by `UserInfo.Id`. |
| `TypeWithMaxLevel` | `HeroType` | public get | HeroType of the highest-level hero. |
| `MaxPartyLevel` | `int` | public get | Max of `CurrentHero.Level` and party members' levels (via `ExpHelper.Calc`). |
| `MinDefaultHeroesLevel` | `int` | public get | Min level among default (starter) hero types owned by account. |
| `CurrentHeroLevel` | `int` | public get | `CurrentHero.Level` shortcut. |
| `isTutorial` / `isHome` / `isCastle` / `isHomeOrCastle` / `isRaid` / `isDungeon` / `isMap` / `isOnline` / `isSinglePlayer` / `isDragonArena` / `isNazgulArena` / `isBossArena` / `isInfinityTower` / `isDarkTower` / `isSingleArena` / `isTimedMission` | `bool` | public get | Scene/context flags via `InfoGameManager.current`. |
| `NeedShowActivePromotions` / `NeedShowStartPackage` | `bool` | public get/set | PlayerPrefs-backed. |
| `RequiredConnection` | `bool` | public get | `!isSinglePlayer`. |
| `CountKillMob` / `CountKillBoss` | `int` | public get/set | PlayerPrefs-backed device stats. |
| `SendVersion` | `string` | public get | `"${version}.${platformInt}"`. |

### Methods (static)

| Signature | Returns | Description |
|-----------|---------|-------------|
| `ResetProgress()` | `void` | Clears PlayerPrefs, resets `LocalSettings`, clears promotions, calls `OnLogout()`. |
| `OnLogout()` | `void` | Clears heroes, clears Photon auth, clears promotions. |
| `ClearHeroes()` | `void` | `heroes.Clear()`. |
| `GetHeroIdByType(HeroType type)` | `long` | Returns hero ID for given type owned by current account, or `-1`. |
| `GetHeroView(long heroId)` | `HeroView` | `heroes.TryGetValue`; logs error & returns `CurrentHero` on miss. |
| `TryGetHeroDataById(long heroId, out HeroData heroData)` | `bool` | Casts `HeroView` → `HeroData`; returns `false` if not found. |
| `GetHeroViewByType(HeroType heroType)` | `HeroView` | Combines `GetHeroIdByType` + indexer lookup. |
| `GetMyHeroes()` | `List<HeroView>` | Returns up to 3 heroes where `AccountId == UserInfo.Id`. |
| `GetMyDefendParty()` | `List<HeroView>` | Returns empty list (stub). |
| `UpdateHero(HeroView view)` | `void` | Upserts into `heroes[view.Id]`, posts `OnUpdateHeroView` notification. |
| `SetLeader(long heroId)` | `void` | Sets `UserInfo.HeroId`, updates GameAnalytics custom area. |
| `HeroIsLocked(HeroType heroType)` | `bool` | `HeroHelper.HeroIsLocked(type) && GetHeroIdByType(type) == -1`. |
| `FindQuestsOfType<T>(QuestType type)` | `IEnumerable<T>` | Yields quests from `Quests` matching `type`. |
| `FindQuestById<T>(long questId)` | `T` | Returns first quest with matching `Id` or `null`. |
| `FindQuestByNPC(NpcType type)` | `List<BaseQuest>` | Returns accepted quests for NPC (skips unavailable `GameEventQuestModel`). |
| `GetMissionQuest(int levelNumber)` | `BaseQuest` | Finds accepted mission/daily tower quest for level. |
| `UpdateLocalQuests(bool notify = true)` | `void` | Rebuilds `localQuests` from `LocalQuestsBase.Available` using `UserInfo.LocalQuestStatus` bitmask; posts `OnQuestUpdate` if `notify`. |
| `UpdateExp(int amount, ExperienceType type, bool waitForScreenClosed = false)` | `void` | Calls `AddExp`, updates `LocalSettings.DeviceUserLastHeroTypeExp`, posts `OnAddExp` notification with metadata. |
| `AddExp(ref int amount, ExperienceType type, out HeroData data)` | `void` (private) | Caps exp at max level, adds to `FakeExp`, distributes party exp for `Mission` type (30% to alive party members). |
| `RollbackExp()` | `void` | Resets `FakeExp` to 0 for current hero and party. |
| `UpdateSkillForHero(int skillIndex)` | `void` | Calls `((HeroData)CurrentHero).UpgradeSkill(skillIndex)`. |
| `AddHealPotion(int count)` / `AddManaPotion(int count)` | `void` | Increments `UserInfo.HealthPotions` / `ManaPotions`, posts notification. |
| `AddGeneratedItems(IEnumerable<InvGameItem> items, ExperienceType type = ExperienceType.None)` | `void` | Handles special item IDs: `-5000`→exp, `22`→heal potion, `23`→mana potion, others→`CurrentHero.HeroInventory.AddItem`. |
| `OnMissionFinished(int missionId, Funds funds, List<InvGameItem> items)` | `void` | Adds funds from items, logs statistics. |
| `OnQuestComplete(BaseQuest questItem, List<InvGameItem> rewardItems)` | `void` | Tallies exp/funds from rewards, logs statistics. |

> **Reflection Note:** `heroes`, `_progress`, `localQuests`, `_randomSeed`, `_token`, `partyDefenders` are `private static`. External assembly must use `BindingFlags.NonPublic | BindingFlags.Static`.

---

## 2. `HeroView` (interface) & `HeroData` (concrete class)

**Namespace:** (global)  
**Lines:** 113775–113794 (interface), 113796–114030 (class)

### `HeroView` — Interface (public)

| Member | Type | Access | Notes |
|--------|------|--------|-------|
| `Id` | `long` | get | |
| `Type` | `HeroType` | get | |
| `Exp` | `int` | get | |
| `Level` | `int` | get | Derived from `Exp`. |
| `AccountId` | `long` | get | |
| `AccountName` | `string` | get | |
| `Party` | `List<HeroView>` | get | Lazy-resolved from `partyIds` via `AccountState.GetHeroView`. |
| `HeroInventory` | `Inventory` | get | **Note:** Property type is `Inventory` (class name), not `HeroInventory`. |
| `GetSkillLevel(int skillId)` | `byte` | method | `skillId` ∈ [0,2]. |

> **Resolution:** `HeroData` is the **live in-memory runtime type**; `HeroView` is the contract. Server DTOs (`HeroResponseData`, `HeroDTO`, `HeroProfileResponse`) deserialize into `HeroData` via its constructors.

### `HeroData` : `HeroView` — `[Serializable]` class

#### Fields (instance)

| Name | Type | Access | Notes |
|------|------|--------|-------|
| `FakeExp` | `int` | public | Transient exp pending commit (used for level-up animation). |
| `_cacheLevel` | `int` | **private** | `-1` = dirty; caches `ExpHelper.Calc(Exp).level`. |
| `exp` | `ObscuredInt` | **private** | Backing for `Exp`. **Reflection required.** |
| `partyIds` | `long[]` | **private** | Raw party member hero IDs. **Reflection required.** |
| `party` | `List<HeroView>` | **private** | Lazy cache. **Reflection required.** |
| `skills` | `ObscuredByte[3]` | **private** | Skill levels packed as base-100 digits in DTOs. **Reflection required.** |

#### Properties (instance)

| Name | Type | Access | Description |
|------|------|--------|-------------|
| `Id` | `long` | public get, **private set** | |
| `Type` | `HeroType` | public get, **private set** | |
| `Exp` | `int` | public get/set | Getter: `(int)exp + FakeExp`. Setter: clears `FakeExp`, sets `exp`, invalidates `_cacheLevel`. |
| `Level` | `int` | public get | Lazy: `ExpHelper.Calc(Exp).level` (byte). |
| `AccountId` | `long` | public get, **private set** | |
| `AccountName` | `string` | public get, **private set** | |
| `HeroInventory` | `Inventory` | public get, **private set** | Constructed in ctors with `useCommon = (AccountId == AccountState.UserInfo.Id)`. |
| `Party` | `List<HeroView>` | public get | Lazy: builds from `partyIds` via `AccountState.GetHeroView`. |

#### Constructors

| Signature | Description |
|-----------|-------------|
| `HeroData(HeroResponseData data)` | Primary live constructor from Photon response. Unpacks `Skills` int → 3 bytes (base-100). Converts `data.Inventory` (`ItemResponseData[]`) → `InvGameItem[]`. |
| `HeroData(HeroDTO dto)` | From DTO (dictionary-based). `dto.Inventory` is `List<Dictionary<byte,object>>`; each deserialized via `ItemResponseData.Deserialize`. |
| `HeroData(HeroProfileResponse response)` | From profile lookup. No party (`partyIds = new long[0]`). Inventory via `ItemResponseData.DeserializeToGameItems`. |
| `HeroData()` | **private** — used by `CreateNewHero`. **Reflection required.** |

#### Methods (instance)

| Signature | Returns | Description |
|-----------|---------|-------------|
| `GetSkillLevel(int skillId)` | `byte` | Returns `skills[skillId]`. |
| `UpgradeSkill(int skillId)` | `void` | `++skills[skillId]`. |
| `ChangeParty(int index, long newHeroId)` | `void` | Updates `partyIds[index]`, nulls `party` cache. |
| `CreateNewHero(int id, HeroType type, params long[] partyMembers)` | `HeroData` (static) | Factory: `AccountId=1`, `AccountName="offline"`, `Exp=0`, empty inventory with `useCommon=true`, adds default weapon/armor via `AddDefaultItem`, skills = `[1,1,1]`. |
| `GetBuddyIndex(long id)` | `int` | Index in `partyIds` or `-1`. |
| `AddDefaultItem(EquippedSlotType slot)` | `void` (private) | Creates `InvGameItem` from `InvDatabase.Instance.GetItem(DefaultWeapon/DefaultArmor)`, adds & equips. |
| `DefaultWeapon(HeroType)` / `DefaultArmor(HeroType)` | `int` (static) | Maps hero type → base item ID (e.g., SwordsMan weapon=73, armor=87). |
| `Equals(object)` / `GetHashCode()` | `bool` / `int` | Equality by `Id`. |

> **Reflection Note:** `exp`, `partyIds`, `party`, `skills`, `_cacheLevel` are `private`. The parameterless ctor is `private`. External assembly needs `BindingFlags.NonPublic | BindingFlags.Instance`.

---

## 3. `Inventory` (used as `HeroInventory` property type)

**Namespace:** (global)  
**Class name:** `Inventory` (line 115104–115631)  
**Note:** Property `HeroData.HeroInventory` returns `Inventory`, **not** a type named `HeroInventory`.

### Fields (instance)

| Name | Type | Access | Notes |
|------|------|--------|-------|
| `useCommon` | `bool` | **private** | If true, `Items` merges `AccountState.CommonItems`. **Reflection required.** |
| `items` | `List<InvGameItem>` | **private** | Backing for `Equiped` and `Items`. **Reflection required.** |
| `_bonusCache` | `StatsBonus` | **private** | Cached stat bonus from equipped items. **Reflection required.** |
| `_buyCallback` / `buyingItem` / `_onUpdate` | delegates/fields | **private** | Async purchase flow. **Reflection required.** |

### Properties (instance)

| Name | Type | Access | Description |
|------|------|--------|-------------|
| `Equiped` | `List<InvGameItem>` | public get | Returns `items` directly (equipped items only). |
| `Items` | `List<InvGameItem>` | public get | If `useCommon`: new list = `items + AccountState.CommonItems`; else `items`. |
| `PocketItemsCount` | `int` | public static get | Count of non-pocket items in `AccountState.CurrentHero.HeroInventory.Items`. |
| `GemsCount` | `int` | public static get | Count of `SlotType.Gem` items in current hero inventory. |

### Constructors

| Signature | Description |
|-----------|-------------|
| `Inventory(bool useCommon, IEnumerable<InvGameItem> items)` | Initializes `useCommon`, copies `items` to new list. |

### Methods (instance)

| Signature | Returns | Description |
|-----------|---------|-------------|
| `AddItem(InvGameItem item)` | `void` | **Requires `useCommon=true`**; adds to `AccountState.CommonItems`. Logs error otherwise. |
| `BuyItem(InvBaseItem item, BuyDelegate buyCallback)` | `void` | Sends `BuyItemOp` Photon request; callback on success. |
| `SellItem(InvGameItem item)` | `void` | Sends `SellItemOp` Photon request. |
| `RemoveItem(long id)` | `void` | Removes from both `items` and `AccountState.CommonItems` by `uid`. |
| `EquipItem(InvGameItem item, EquippedSlotType slot)` | `void` | Finds item in `Items` by `uid`, moves from `CommonItems` → `items`, sets `item.slot`, clears `_bonusCache`. |
| `UnequipItem(EquippedSlotType slot)` | `InvGameItem` | Finds equipped item by `slot`, moves to `CommonItems`, sets `slot=None`, clears cache. Returns item or `null`. |
| `GetEquipedItems(SlotType type)` | `List<InvGameItem>` | Filters `Equiped` by `baseItem.slot == type`. |
| `GetEquipedItem(EquippedSlotType slot)` | `InvGameItem` | Returns first equipped item with matching `slot` or `null`. |
| `GetNumberOfItemsByBaseId(int id16)` | `int` | Counts across `Items` (includes common). |
| `GetAnyItemByBaseId(int id16)` | `InvGameItem` | First match in `Items` or `null` (logs error). |
| `Sync(HeroType heroType, Action onUpdate)` | `void` | Serializes `Equiped` to `Hashtable[]`, sends `UpdateInventoryOp`. |
| `ClearCache()` | `void` | Nulls `_bonusCache`. |
| `CalculateStatsBonus()` | `StatsBonus` | Sums `CalculateStats()` of all `Equiped` items; caches. |

### Static Methods

| Signature | Returns | Description |
|-----------|---------|-------------|
| `UpdateEquipment(Inventory, BaseUnitCharacter, bool forUIScreen)` | `void` | Instantiates weapon/armor/wings attachments on unit, applies craft level, adds `InventoryBuff`. |
| `PrepareItemForInventory(GameObject)` | `GameObject` | Sets layer, disables shaders/effects, plays shop idle animation. |
| `CreateDoll(HeroView, Transform, Camera, Vector3)` | `BaseUnitCharacter` | Instantiates hero prefab, sets level, calls `UpdateEquipment`. |
| `CreateDoll(GameObject, Vector3, Transform, bool)` | `GameObject` | Prefab-based doll creator. |

> **Reflection Note:** `useCommon`, `items`, `_bonusCache`, `_buyCallback`, `buyingItem`, `_onUpdate` are `private`.

---

## 4. `InvGameItem` — `[Serializable]`

**Namespace:** (global)  
**Lines:** 95200–95682

### Fields (instance)

| Name | Type | Access | Notes |
|------|------|--------|-------|
| `lastUid` | `long` | **private static** | Auto-increment UID generator. **Reflection required.** |
| `uid` | `long` | public | Unique instance ID. |
| `slot` | `EquippedSlotType` | public | Equipment slot (None = in bag). |
| `itemLevelOrCount` | `int` | **private** | Dual purpose: level (gear) or count (consumables). **Reflection required.** |
| `mBaseItem` | `InvBaseItem` | **private** | Cached DB lookup. **Reflection required.** |
| `mBaseItemID` | `int` | **private** (serialized) | Backing for `baseItemID`. **Reflection required.** |

### Properties (instance)

| Name | Type | Access | Description |
|------|------|--------|-------------|
| `Equiped` | `bool` | public get | `slot != EquippedSlotType.None`. |
| `ItemLevelOrCount` | `int` | public get | Raw `itemLevelOrCount`. |
| `Count` | `int` | public get / **private set** | If `Craftable`: 1; else `itemLevelOrCount`. |
| `CraftLevel` | `int` | public get / **private set** | Decodes via `CraftHelper.CraftParamsFromItemLevel`. 0 if not craftable. |
| `CraftMaxLevel` | `int` | public get / **private set** | Max craft level for this item. |
| `CraftBonus` | `int` | public get / **private set** | Current craft bonus %. |
| `baseItemID` | `int` | public get/set | Sets `mBaseItemID`; clears `mBaseItem` cache on set. |
| `baseItem` | `InvBaseItem` | public get | Lazy: `InvDatabase.Instance.GetItem(baseItemID)`. Logs error if ID < 0. |
| `name` | `string` | public get | `baseItem.Name`. |
| `description` | `string` | public get | Base description or generated stats. |
| `SellPrice` | `Funds` | public get | `ItemHelper.SellFunds(baseItem.BasePrice, itemLevelOrCount, quality, craftable)`. |
| `Craftable` | `bool` | public get | `baseItem != null && baseItem.Craftable`. |

### Constructors

| Signature | Description |
|-----------|-------------|
| `InvGameItem(ItemResponseData data)` | From Photon response: `uid=data.Id`, `baseItemID=data.TypeId`, `slot=(EquippedSlotType)data.Slot`, `itemLevelOrCount=data.Level`. |
| `InvGameItem(long id, int typeid, EquippedSlotType slot, int level)` | Full explicit constructor. |
| `InvGameItem(int id)` | Calls `CommonInit(id)`; `uid = lastUid++`. |
| `InvGameItem(int id, int level)` | `CommonInit(id)` + `itemLevelOrCount = level`. |
| `InvGameItem(InvBaseItem bi)` | `mBaseItem = bi`; `CommonInit(bi.id16)`. |
| `InvGameItem(InvGameItem otherItem)` | Copy ctor: copies base item, level, slot; new UID. |

### Static Factory Methods

| Signature | Returns | Description |
|-----------|---------|-------------|
| `Create(int id, int countOrLevel = 0)` | `InvGameItem` | `new InvGameItem(id) { itemLevelOrCount = countOrLevel }`. |
| `CreateItems(Funds funds)` | `IEnumerable<InvGameItem>` | Creates virtual currency items: Gold(`-3000`), Crystal(`-4000`), Teeth(`-7000`). |
| `CreateFunds(IEnumerable<InvGameItem> items)` | `Funds` | Sums virtual currency items into `Funds` struct. |

### Methods (instance)

| Signature | Returns | Description |
|-----------|---------|-------------|
| `CalculateStats(InvGameItem upgradeGem = null)` | `List<InvStat>` | Computes stats with optional gem bonus (`CraftHelper.GetGemParams`). |
| `Craft(int addCraftBonus)` | `void` | Increments `CraftLevel`, adds `CraftBonus`; logs error if not craftable. |
| `Equals(object)` / `GetHashCode()` / `CompareTo(object)` | overrides | Equality by `uid`; sorting by hero-type affinity, equipped status, min hero level, price. |

> **Reflection Note:** `lastUid`, `itemLevelOrCount`, `mBaseItem`, `mBaseItemID` are `private`. `Count`/`CraftLevel`/`CraftMaxLevel`/`CraftBonus` have `private set`.

---

## 5. `InvDatabase` — MonoBehaviour Singleton

**Namespace:** (global)  
**Lines:** 94999–95199

### Fields

| Name | Type | Access | Notes |
|------|------|--------|-------|
| `FILE_NAME` | `const string` | public | `"Store.db"` |
| `URL` | `const string` | public | S3 CDN URL. |
| `sellFactor` | `const float` | public | `0.5f` |
| `databaseID` | `int` | public | |
| `items` | `List<InvBaseItem>` | public | **All item definitions loaded from DB.** |
| `iconAtlas` | `UIAtlas` | public | NGUI atlas. |
| `instance` | `InvDatabase` | **private static** | Singleton backing. **Reflection required.** |

### Properties

| Name | Type | Access | Description |
|------|------|--------|-------------|
| `Instance` | `InvDatabase` | public static get | Finds active `InvDatabase` in scene, `DontDestroyOnLoad`. |
| `PATH` | `string` | public static get | `Application.persistentDataPath + "/Store.db"` |
| `Version` | `int` | public static get/set | PlayerPrefs `InvDatabaseVersion`. |

### Methods (instance)

| Signature | Returns | Description |
|-----------|---------|-------------|
| `GetItem(int id)` | `InvBaseItem` | Linear search `items` for `id16 == id`; logs error & returns `null` if not found. |
| `FindByName(string exact)` | `InvBaseItem` | Linear search by `name`. |
| `GetItemInfoWithStorage()` | `void` | Calls `SyncStorage()` on each item. |
| `UpdateDataBase()` | `void` | Empty (stub). |
| `SetDefaultVisual(ref InvBaseItem item)` | `void` | Assigns icon/prefab/atlas from default item for hero type/slot (weapon/armor). |
| `ExportToFile()` / `ImportFromFile()` | `void` / `List<InvBaseItem>` | Stubs. |
| `InvBaseItemSerializeInvBaseItem(InvBaseItem)` | `Hashtable` | Serializes to `Dictionary<byte,object>` using `CustomParameterCode` (e.g., 183=slot, 172=minLevel, 192=gold, 191=crystal, 83=teeth, 184=id16, 188=type, 171=quality, 182=defaultCount, 68=stats, 195=name). |

> **Item Categorization:** `InvBaseItem.slot` (`SlotType` enum) defines category: `Weapon`, `Armor`, `Ring`, `Wings`, `Gem`, `GemChest`, `Potion`, `Scroll`, `Chest`, etc. `InvBaseItem.Type` (`HeroType`) restricts equippability (e.g., `HeroType.SwordsMan` weapon only for SwordsMan). `InvBaseItem.Quality` (`QualityType`: Normal, Legendary, Crystal, Exclusive, Dungeon) defines rarity.

---

## 6. `InvBaseItem` (Item Definition)

**Namespace:** (global)  
**Lines:** 94764–94996

### Fields (public)

| Name | Type | Description |
|------|------|-------------|
| `id16` | `int` | Database ID (matches `InvGameItem.baseItemID`). |
| `name` | `string` | Display name key. |
| `slot` | `SlotType` | **Category**: Weapon, Armor, Ring, Wings, Gem, GemChest, Potion, Scroll, Chest, etc. |
| `minHeroLevel` | `int` | Minimum hero level to equip. |
| `stats` | `List<InvStat>` | Base stats (damage, armor, hp, mp, etc.). |
| `attachment` | `GameObject` | 3D model prefab for equip visualization. |
| `prefabName` | `string` | Resource path. |
| `iconName` / `iconAtlas` | UI | NGUI sprite reference. |
| `Type` | `HeroType` | Hero class restriction (`Any` = universal). |
| `Quality` | `QualityType` | Normal, Legendary, Crystal, Exclusive, Dungeon. |
| `Craftable` | `bool` | Can be upgraded via crafting. |
| `defaultItemOrCount` | `int` | Default level (gear) or count (consumables). |
| `Gold` / `Crystals` / `Teeth` | `int` | Buy prices. |
| `BasePrice` | `Funds` | Computed price struct. |
| `BuyPrice` | `Funds` | Alias for `BasePrice`. |
| `Description` | `string` | Optional override description. |

### Static Helper

| Signature | Returns | Description |
|-----------|---------|-------------|
| `IsPotion(int id16)` | `bool` | Checks `BaseItemType` enum for potion types. |

---

## 7. Enums — Full Value Lists

### `HeroType : byte` (line 16631–16641)

| Value | Name | Byte |
|-------|------|------|
| 0 | `AxeMan` | 0 |
| 1 | `SwordsMan` | 1 |
| 2 | `Archer` | 2 |
| 3 | `Mage` | 3 |
| 4 | `Any` | 4 |
| 5 | `Pandaren` | 5 |
| 6 | `Duelist` | 6 |
| 7 | `Engineer` | 7 |

> Used in: `HeroData.Type`, `InvBaseItem.Type`, `AccountState.TypeWithMaxLevel`, `HeroHelper.DefaultTypes`.

---

### `ExperienceType` (line 7097–7104)

| Value | Name |
|-------|------|
| 0 | `None` |
| 1 | `Mission` |
| 2 | `Quest` |
| 3 | `Raid` |
| 4 | `Solo` |

> Used in: `AccountState.UpdateExp`, `AddGeneratedItems`, `FinishLevelHelper`, quest rewards.

---

### `EquippedSlotType : byte` (line 16258–16272)

| Value | Name |
|-------|------|
| 0 | `None` |
| 1 | `Weapon` |
| 2 | `Armor` |
| 3 | `Ring1` |
| 4 | `Ring2` |
| 5 | `Ring3` |
| 6 | `Ring4` |
| 7 | `Scroll1` |
| 8 | `Scroll2` |
| 9 | `Scroll3` |
| 10 | `Scroll4` |
| 11 | `Wings` |

> Used in: `InvGameItem.slot`, `Inventory.EquipItem/UnequipItem/GetEquipedItem`, `HeroData.AddDefaultItem`.

---

### `SlotType` (referenced in `InvBaseItem.slot`, `Inventory.IsPocketItem/IsItemShownInInventory`)

> Defined in `Common.Types.Items` namespace. Key values observed in code:
> - `Weapon`, `Armor`, `Ring`, `Wings`, `Gem`, `GemChest`, `Potion`, `Scroll`, `Chest`, `None`

---

### `HeroType` Default Weapon/Armor Mapping (from `HeroData.DefaultWeapon/DefaultArmor`)

| HeroType | Weapon ID | Armor ID |
|----------|-----------|----------|
| SwordsMan | 73 | 87 |
| Archer | 101 | 117 |
| AxeMan | 45 | 59 |
| Mage | 444 | 440 |
| Others | 0 | 0 |

---

## 8. Reflection Access Summary for EEHOffline.dll

| Target | Member | Access | BindingFlags Required |
|--------|--------|--------|----------------------|
| `AccountState` | `heroes` | `private static` | `NonPublic \| Static` |
| `AccountState` | `_progress` | `private static` | `NonPublic \| Static` |
| `AccountState` | `localQuests` | `private static` | `NonPublic \| Static` |
| `AccountState` | `_randomSeed` | `private static` | `NonPublic \| Static` |
| `AccountState` | `_token` | `private static` | `NonPublic \| Static` |
| `AccountState` | `partyDefenders` | `private static` | `NonPublic \| Static` |
| `HeroData` | `exp` | `private` | `NonPublic \| Instance` |
| `HeroData` | `partyIds` | `private` | `NonPublic \| Instance` |
| `HeroData` | `party` | `private` | `NonPublic \| Instance` |
| `HeroData` | `skills` | `private` | `NonPublic \| Instance` |
| `HeroData` | `_cacheLevel` | `private` | `NonPublic \| Instance` |
| `HeroData` | `.ctor()` | `private` | `NonPublic \| Instance` |
| `Inventory` | `useCommon` | `private` | `NonPublic \| Instance` |
| `Inventory` | `items` | `private` | `NonPublic \| Instance` |
| `Inventory` | `_bonusCache` | `private` | `NonPublic \| Instance` |
| `Inventory` | `_buyCallback` / `buyingItem` / `_onUpdate` | `private` | `NonPublic \| Instance` |
| `InvGameItem` | `lastUid` | `private static` | `NonPublic \| Static` |
| `InvGameItem` | `itemLevelOrCount` | `private` | `NonPublic \| Instance` |
| `InvGameItem` | `mBaseItem` | `private` | `NonPublic \| Instance` |
| `InvGameItem` | `mBaseItemID` | `private` | `NonPublic \| Instance` |
| `InvDatabase` | `instance` | `private static` | `NonPublic \| Static` |

> All other listed members are `public` and accessible normally.

---

## 9. Wire-Protocol Relevance (DTO → Object Mapping)

The `ServerOperationMapper` (in `Zadzen.Operations`) uses `Dictionary<byte,object>` → `Activator.CreateInstance(TR, dict)` via `[DataMember(Code=N)]` attributes. Key codes (from `Common.Operations.CustomParameterCode`):

| Code | Name | Used By |
|------|------|---------|
| 185 | `Uid` | `ItemResponseData.Id` → `InvGameItem.uid` |
| 184 | `BaseItemId` | `ItemResponseData.TypeId` → `InvGameItem.baseItemID` |
| 183 | `Slot` | `ItemResponseData.Slot` → `InvGameItem.slot` |
| 182 | `ItemLevelOrCount` | `ItemResponseData.Level` → `InvGameItem.itemLevelOrCount` |
| 193 | `Id` | `HeroResponseData.Id` → `HeroData.Id` |
| 225 | `UserId` | `HeroResponseData.UserId` → `HeroData.AccountId` |
| 195 | `PartyName` | `HeroResponseData.PartyName` → `HeroData.AccountName` |
| 188 | `Type` | `HeroResponseData.Type` → `HeroData.Type` |
| 187 | `Experience` | `HeroResponseData.Experience` → `HeroData.Exp` |
| 186 | `Party` | `HeroResponseData.Party` (`long[]`) → `HeroData.partyIds` |
| 159 | `Skills` | `HeroResponseData.Skills` (packed int) → `HeroData.skills[3]` |
| 179 | `Inventory` | `HeroResponseData.Inventory` (`ItemResponseData[]`) → `HeroData.HeroInventory` |
| 100/99/82 | `ChangeGold`/`ChangeCrystal`/`ChangeTeeth` | `ChangePropertiesDTO` — **absolute totals** via `Funds.Set(AmountType, X)` |
| 98 | `ChangeReputation` | `ChangePropertiesDTO` |
| 70 | `ChangeHeroExp` | `Dictionary<long,int>` — absolute new exp per hero |
| 120/119 | `CreatedQuests`/`UpdatedQuests` | `List<Dictionary<byte,object>>` |
| 118 | `DeletedQuests` | `long[]` |
| 71 | `FinishLevelCode` | `byte?` |

> **ChangePropertiesDTO** fields are **side-channel deltas** applied post-response by `PhotonPeerListener.UpdateChangedProperties` — they are **not** part of the operation's primary response DTO.

---

## 10. Notable Patterns for LocalServer Implementation

1. **Hero Lookup**: All hero access goes through `AccountState.heroes` (`Dictionary<long, HeroView>`). `CurrentHero` = `heroes[UserInfo.HeroId]`. `GetHeroViewByType` → `GetHeroIdByType` → indexer.

2. **Party Resolution**: `HeroData.Party` is lazy; resolves `partyIds` via `AccountState.GetHeroView`. `partyIds` comes from DTO `Party` field (code 186).

3. **Inventory Split**: `Inventory.Items` = equipped (`items`) + common (`AccountState.CommonItems`) when `useCommon=true`. `Equiped` = only `items`. `AddItem` only works when `useCommon=true` (adds to `CommonItems`). `EquipItem` moves from common → equipped.

4. **Exp/Level**: `HeroData.Exp` = `(int)exp + FakeExp`. `Level` = `ExpHelper.Calc(Exp).level` (byte). `FakeExp` used for level-up animation; committed on `Exp` setter or `RollbackExp()`.

5. **Skills**: Stored as `ObscuredByte[3]` (indices 0,1,2). DTO packs as `Skills = skill0 + skill1*100 + skill2*10000`. `GetSkillLevel(i)` returns `skills[i]`.

6. **Item Creation**: `InvGameItem.Create(id, countOrLevel)` is the canonical factory. `ItemResponseData.Deserialize(dict)` → `InvGameItem(dict)` for server responses.

7. **Funds/Currency**: Virtual items use negative base IDs: Gold=-3000, Crystal=-4000, Teeth=-7000. `InvGameItem.CreateFunds(items)` extracts them. `ChangePropertiesDTO` uses **absolute totals**, not deltas.

8. **Database**: `InvDatabase.Instance.GetItem(id)` is the single source of truth for `InvBaseItem` definitions. Items categorized by `SlotType` and restricted by `HeroType`.

---

*End of report. All line references correspond to `Assembly-CSharp.decompiled.cs` in the decompiled folder.*