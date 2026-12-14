using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

namespace EEHOffline
{
    // Cached reflection facade over Assembly-CSharp's live game-state types (AccountState,
    // UserInfo, HeroData, Inventory, InvGameItem, InvBaseItem, InvDatabase, Funds) plus the
    // small set of the game's OWN reward/price formula helpers (ExpHelper, FinishLevelHelper,
    // AbilityHelper) -- handlers call THESE instead of recomputing numbers themselves, so
    // every gold/crystal/exp value a LocalServer handler produces is the game's own math,
    // never fabricated.
    public static class GameTypes
    {
        private static Assembly _asm;
        public static Assembly Asm => _asm ?? (_asm = Reflect.FindAssembly("Assembly-CSharp"));

        private static readonly Dictionary<string, Type> _typeCache = new Dictionary<string, Type>();
        public static Type T(string name)
        {
            Type t;
            if (_typeCache.TryGetValue(name, out t)) return t;
            t = Asm != null ? Asm.GetType(name) : null;
            if (t == null) t = Reflect.FindType(name);
            _typeCache[name] = t;
            return t;
        }

        public static Type AccountStateT => T("AccountState");
        public static Type UserInfoT => T("UserInfo");
        public static Type HeroDataT => T("HeroData");
        public static Type InventoryT => T("Inventory");
        public static Type InvGameItemT => T("InvGameItem");
        public static Type InvBaseItemT => T("InvBaseItem");
        public static Type InvDatabaseT => T("InvDatabase");
        public static Type FundsT => T("Common.Types.Funds");
        public static Type ExpHelperT => T("Common.Helpers.ExpHelper");
        public static Type FinishLevelHelperT => T("Common.Helpers.FinishLevelHelper");
        public static Type FinishRaidHelperT => T("Common.Helpers.FinishRaidHelper");
        public static Type AbilityHelperT => T("Common.Helpers.AbilityHelper");
        public static Type AbilityTypeT => T("AbilityType");
        public static Type MobTypeLevelT => T("MobTypeLevel");
        public static Type KeysT => T("Keys");
        public static Type ObscuredPrefsT => T("CodeStage.AntiCheat.ObscuredTypes.ObscuredPrefs");
        public static Type LocalDataT => T("LocalData");

        // ---- AccountState ----
        public static object GetUserInfo() => Reflect.Field(AccountStateT, "UserInfo").GetValue(null);

        public static IDictionary HeroesDict() => (IDictionary)Reflect.Field(AccountStateT, "heroes").GetValue(null);

        public static IList CommonItems() => (IList)Reflect.Field(AccountStateT, "CommonItems").GetValue(null);

        public static object GetHeroView(long heroId)
            => Reflect.Method(AccountStateT, "GetHeroView", typeof(long)).Invoke(null, new object[] { heroId });

        public static object GetHeroViewByType(object heroTypeBoxed)
            => Reflect.Method(AccountStateT, "GetHeroViewByType").Invoke(null, new object[] { heroTypeBoxed });

        public static long GetHeroIdByType(object heroTypeBoxed)
            => (long)Reflect.Method(AccountStateT, "GetHeroIdByType").Invoke(null, new object[] { heroTypeBoxed });

        public static void UpdateHero(object heroView)
            => Reflect.Method(AccountStateT, "UpdateHero", 1).Invoke(null, new object[] { heroView });

        // Max level across the current party (AccountState.CurrentHeroLevel). Robust: HeroProfile
        // needs this non-optional field (code 182) and must never throw or the response is
        // rejected and its loading alert hangs.
        public static int CurrentHeroLevel
        {
            get { try { return (int)Reflect.Prop(AccountStateT, "CurrentHeroLevel").GetValue(null, null); } catch { return 1; } }
        }

        public static object CurrentHero => Reflect.Prop(AccountStateT, "CurrentHero").GetValue(null, null);

        // ---- UserInfo / Funds ----
        public static object GetFunds(object userInfo) => Reflect.Prop(UserInfoT, "Funds").GetValue(userInfo, null);
        public static void SetFunds(object userInfo, object funds) => Reflect.Prop(UserInfoT, "Funds").SetValue(userInfo, funds, null);

        public static object NewFunds(int gold, int crystal, int teeth)
            => Activator.CreateInstance(FundsT, new object[] { gold, crystal, teeth });

        public static int FundsGold(object funds) => (int)Reflect.Prop(FundsT, "Gold").GetValue(funds, null);
        public static int FundsCrystal(object funds) => (int)Reflect.Prop(FundsT, "Crystal").GetValue(funds, null);
        public static int FundsTeeth(object funds) => (int)Reflect.Prop(FundsT, "Teeth").GetValue(funds, null);

        public static bool FundsHas(object have, object need)
            => (bool)Reflect.Method(FundsT, "Has", 1).Invoke(have, new object[] { need });

        // Deduct `price` from `userInfo.Funds`, persist (Keys + ObscuredPrefs), return false if insufficient.
        public static bool TryDeduct(object userInfo, object price)
        {
            object have = GetFunds(userInfo);
            if (!FundsHas(have, price)) return false;
            object newFunds = NewFunds(FundsGold(have) - FundsGold(price), FundsCrystal(have) - FundsCrystal(price), FundsTeeth(have) - FundsTeeth(price));
            SetFunds(userInfo, newFunds);
            PersistFunds(newFunds);
            return true;
        }

        public static void Credit(object userInfo, int gold, int crystal, int teeth)
        {
            object have = GetFunds(userInfo);
            object newFunds = NewFunds(FundsGold(have) + gold, FundsCrystal(have) + crystal, FundsTeeth(have) + teeth);
            SetFunds(userInfo, newFunds);
            PersistFunds(newFunds);
        }

        // ---- HeroData ----
        public static int HeroExp(object hero) => (int)Reflect.Prop(HeroDataT, "Exp").GetValue(hero, null);
        public static void SetHeroExp(object hero, int exp) => Reflect.Prop(HeroDataT, "Exp").SetValue(hero, exp, null);
        public static long HeroId(object hero) => (long)Reflect.Prop(HeroDataT, "Id").GetValue(hero, null);
        public static long HeroAccountId(object hero) => (long)Reflect.Prop(HeroDataT, "AccountId").GetValue(hero, null);
        public static string HeroAccountName(object hero) => (string)Reflect.Prop(HeroDataT, "AccountName").GetValue(hero, null);
        public static object HeroTypeOf(object hero) => Reflect.Prop(HeroDataT, "Type").GetValue(hero, null);
        public static object HeroInventory(object hero) => Reflect.Prop(HeroDataT, "HeroInventory").GetValue(hero, null);
        public static byte GetSkillLevel(object hero, int skillId)
            => (byte)Reflect.Method(HeroDataT, "GetSkillLevel").Invoke(hero, new object[] { skillId });
        public static void UpgradeSkillOnHero(object hero, int skillId)
            => Reflect.Method(HeroDataT, "UpgradeSkill").Invoke(hero, new object[] { skillId });

        public static object CreateNewHero(int id, object heroTypeBoxed, long[] partyMembers)
            => Reflect.Method(HeroDataT, "CreateNewHero").Invoke(null, new object[] { id, heroTypeBoxed, partyMembers });

        // ---- Inventory (a.k.a. HeroInventory) ----
        public static IEnumerable InventoryItems(object inv) => (IEnumerable)Reflect.Prop(InventoryT, "Items").GetValue(inv, null);
        public static void InventoryAddItem(object inv, object item)
            => Reflect.Method(InventoryT, "AddItem").Invoke(inv, new object[] { item });
        public static void InventoryRemoveItem(object inv, long uid)
            => Reflect.Method(InventoryT, "RemoveItem").Invoke(inv, new object[] { uid });
        public static object InventoryGetAnyItemByBaseId(object inv, int id16)
            => Reflect.Method(InventoryT, "GetAnyItemByBaseId").Invoke(inv, new object[] { id16 });
        public static object InventoryEquipItem(object inv, object item, object slotBoxed)
            => Reflect.Method(InventoryT, "EquipItem").Invoke(inv, new object[] { item, slotBoxed });
        public static object InventoryUnequipItem(object inv, object slotBoxed)
            => Reflect.Method(InventoryT, "UnequipItem").Invoke(inv, new object[] { slotBoxed });

        // Find an item by uid across a hero's own items + shared CommonItems (mirrors Inventory.Items).
        public static object FindItemByUid(object inv, long uid)
        {
            foreach (var it in InventoryItems(inv))
                if (ItemUid(it) == uid) return it;
            return null;
        }

        // ---- InvGameItem ----
        public static object ItemCreate(int baseId, int countOrLevel)
            => Reflect.Method(InvGameItemT, "Create").Invoke(null, new object[] { baseId, countOrLevel });
        public static long ItemUid(object item) => (long)Reflect.Field(InvGameItemT, "uid").GetValue(item);
        public static int ItemBaseId(object item) => (int)Reflect.Prop(InvGameItemT, "baseItemID").GetValue(item, null);
        public static object ItemBase(object item) => Reflect.Prop(InvGameItemT, "baseItem").GetValue(item, null);
        public static int ItemLevelOrCount(object item) => (int)Reflect.Prop(InvGameItemT, "ItemLevelOrCount").GetValue(item, null);
        public static object ItemSlot(object item) => Reflect.Field(InvGameItemT, "slot").GetValue(item);
        public static bool ItemEquiped(object item) => (bool)Reflect.Prop(InvGameItemT, "Equiped").GetValue(item, null);
        public static object ItemSellPrice(object item) => Reflect.Prop(InvGameItemT, "SellPrice").GetValue(item, null);
        public static bool ItemCraftable(object item) => (bool)Reflect.Prop(InvGameItemT, "Craftable").GetValue(item, null);
        public static void ItemCraft(object item, int addCraftBonus)
            => Reflect.Method(InvGameItemT, "Craft").Invoke(item, new object[] { addCraftBonus });

        // ---- InvBaseItem / InvDatabase ----
        public static object InvDbInstance => Reflect.Prop(InvDatabaseT, "Instance").GetValue(null, null);
        public static object GetBaseItem(int id16) => Reflect.Method(InvDatabaseT, "GetItem").Invoke(InvDbInstance, new object[] { id16 });
        public static object BaseItemBuyPrice(object baseItem) => Reflect.Prop(InvBaseItemT, "BuyPrice").GetValue(baseItem, null);
        public static int BaseItemId16(object baseItem) => (int)Reflect.Field(InvBaseItemT, "id16").GetValue(baseItem);
        public static int BaseItemMinHeroLevel(object baseItem) => (int)Reflect.Prop(InvBaseItemT, "MinHeroLevel").GetValue(baseItem, null);

        // ---- ExpHelper / FinishLevelHelper / FinishRaidHelper / AbilityHelper ----
        public static int ExpHelperGetExp(int level)
            => (int)Reflect.Method(ExpHelperT, "GetExp", typeof(int)).Invoke(null, new object[] { level });

        // FinishLevelHelper.GetExp(Dictionary<MobTypeLevel,ushort> mobs, byte heroLevel)
        public static int CombatExp(IDictionary mobTypeLevelToCount, byte heroLevel)
        {
            var m = Reflect.Method(FinishLevelHelperT, "GetExp", 2);
            return (int)m.Invoke(null, new object[] { mobTypeLevelToCount, heroLevel });
        }

        public static object NewMobTypeLevel(short packed) => Activator.CreateInstance(MobTypeLevelT, new object[] { packed });

        // Converts the wire MobsKill dict (Dictionary<short,object> code=158, key packs mob
        // type+level, value = kill count) into the Dictionary<MobTypeLevel,ushort> the game's
        // own FinishLevelHelper.GetExp expects -- reusing the exact conversion
        // LevelProgress.MakeSerializedRequest performs client-side.
        public static IDictionary BuildMobTypeLevelCounts(IDictionary wireMobsKill)
        {
            Type dictType = typeof(Dictionary<,>).MakeGenericType(MobTypeLevelT, typeof(ushort));
            IDictionary result = (IDictionary)Activator.CreateInstance(dictType);
            if (wireMobsKill == null) return result;
            foreach (DictionaryEntry kv in wireMobsKill)
            {
                short key = Convert.ToInt16(kv.Key);
                ushort count = checked((ushort)Convert.ToInt32(kv.Value));
                result[NewMobTypeLevel(key)] = count;
            }
            return result;
        }

        public static object FinishRaidHelperGetFunds(object raidTypeBoxed, byte raidBossLevel)
            => Reflect.Method(FinishRaidHelperT, "GetFunds").Invoke(null, new object[] { raidTypeBoxed, raidBossLevel });

        public static object AbilityHelperGetFunds(byte abilityValue, object abilityTypeBoxed)
            => Reflect.Method(AbilityHelperT, "GetFunds").Invoke(null, new object[] { abilityValue, abilityTypeBoxed });

        // ---- Persistence helpers (reuse existing conventions from SaveManager.BuyOffline) ----
        private static MethodInfo _keysSetInt;
        public static void KeysSetInt(string key, int value)
        {
            if (_keysSetInt == null) _keysSetInt = Reflect.Method(KeysT, "SetInt", typeof(string), typeof(int));
            _keysSetInt.Invoke(null, new object[] { key, value });
        }

        public static void ObscuredPrefsSave()
        {
            try { Reflect.Method(ObscuredPrefsT, "Save", 0).Invoke(null, null); }
            catch (Exception ex) { UnityEngine.Debug.Log("[LocalServer] ObscuredPrefs.Save error: " + ex); }
        }

        public static void LocalDataSaveToDisk()
        {
            try
            {
                var inst = Reflect.Prop(LocalDataT, "Instance").GetValue(null, null);
                Reflect.Method(LocalDataT, "SaveToDisk").Invoke(inst, null);
            }
            catch (Exception ex) { UnityEngine.Debug.Log("[LocalServer] LocalData.SaveToDisk error: " + ex); }
        }

        public static void PersistFunds(object funds)
        {
            KeysSetInt("offline_Gold", FundsGold(funds));
            KeysSetInt("offline_Crystal", FundsCrystal(funds));
            KeysSetInt("offline_Teeth", FundsTeeth(funds));
            ObscuredPrefsSave();
        }

        private static MethodInfo _keysGetInt;
        public static int KeysGetInt(string key, int def)
        {
            if (_keysGetInt == null) _keysGetInt = Reflect.Method(KeysT, "GetInt", typeof(string), typeof(int));
            return (int)_keysGetInt.Invoke(null, new object[] { key, def });
        }

        // LocalQuestStatus is a 64-bit mask (21 quests x 3 state bits = bits 0..62). ObscuredPrefs
        // stores only int32, so persist it as two int keys (lo/hi). Storing it as a single int
        // truncated the Completed(>=bit32)/Rewarded(>=bit42) bits, which made claimed quests
        // reopen on restart.
        public static void PersistQuestMask(long mask)
        {
            KeysSetInt("offline_LocalQuestStatus_lo", (int)(mask & 0xFFFFFFFFL));
            KeysSetInt("offline_LocalQuestStatus_hi", (int)((mask >> 32) & 0xFFFFFFFFL));
            ObscuredPrefsSave();
        }

        public static long LoadQuestMask()
        {
            long lo = (uint)KeysGetInt("offline_LocalQuestStatus_lo", 0);
            long hi = (uint)KeysGetInt("offline_LocalQuestStatus_hi", 0);
            return (hi << 32) | lo;
        }

        // Call after any handler mutates account/hero/item state: mirrors the game's own
        // full-state save (AccountProgress.SynchronizeWithServer, already patched to call this).
        public static void SaveAll()
        {
            LocalDataSaveToDisk();
            ObscuredPrefsSave();
        }
    }
}
