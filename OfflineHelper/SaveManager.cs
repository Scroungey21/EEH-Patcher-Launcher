using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace EEHOffline
{
    // Reflection-based offline helpers injected into Assembly-CSharp via Mono.Cecil.
    // Reflection is used deliberately: it lets us touch the game's generic collections,
    // Obscured* value types and Funds math in ordinary C# instead of hand-written CIL.
    // Partial: the Phase 5 premium-hero code (earn route, fixed ids, exp for ids 4-6) lives in
    // SaveManager.PremiumHeroes.cs. Every member the patcher injects keeps its name and signature.
    public static partial class SaveManager
    {
        private const int LifePotionBaseId = 22;
        private const int ManaPotionBaseId = 23;
        private const int LifePotionFivePackId = 24;
        private const int LifePotionTenPackId = 25;
        private const int ManaPotionFivePackId = 26;
        private const int ManaPotionTenPackId = 27;

        private static Assembly _asm;
        private static Assembly Asm
        {
            get
            {
                if (_asm == null)
                {
                    foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
                    {
                        if (a.GetName().Name == "Assembly-CSharp") { _asm = a; break; }
                    }
                }
                return _asm;
            }
        }

        private static int FundsField(object funds, Type fundsT, string prop)
        {
            return (int)fundsT.GetProperty(prop).GetValue(funds, null);
        }

        // ===========================================================================
        // Account-identity consistency -- root fix for the inventory + hero-switch NRE.
        //
        // The dev-offline bootstrap builds the 4 party heroes via HeroData.CreateNewHero,
        // which hard-codes HeroData.AccountId = 1. But AccountState.UserInfo is a fresh
        // `new UserInfo()` whose Id defaults to 0 and is never set by the patched
        // ChooseHeroMenu.Start bootstrap. Every "is this hero mine?" lookup filters on
        // `value.AccountId == UserInfo.Id`, so 1 != 0 breaks all of them:
        //   * GetHeroIdByType / GetHeroViewByType return -1 / null.
        //   * UIInventory.OpenInventory does GetHeroViewByType(currentHeroType).HeroInventory
        //     -> NullReferenceException before `slots` is assigned -> the whole inventory
        //        screen dies (empty bag, purchased items invisible) + Filter/ClearSlots NRE
        //        cascade.
        //   * ChooseHeroMenu.OnHeroSelectionConfirm does SetLeader(GetHeroIdByType(type))
        //     -> SetLeader(-1) -> heroes[-1] KeyNotFound -> "failed to switch character".
        //
        // Fix: make UserInfo.Id equal the leader's AccountId. CurrentHero
        // (= heroes[UserInfo.HeroId]) is by definition one of the player's own heroes, so
        // its AccountId is the correct owner id. This makes the AccountId==UserInfo.Id
        // filter behave as designed -- owned heroes match, un-owned heroes (never in the
        // dict) still return -1 so AccountState.IsHeroLocked stays correct. Idempotent +
        // null-safe, and forward-compatible with real server data (the normal HeroData
        // ctors set AccountId = data.UserId).
        // ===========================================================================
        public static void EnsureAccountIdentity()
        {
            try
            {
                var asm = Asm;
                if (asm == null) return;
                var accountStateT = asm.GetType("AccountState");
                var userInfoT = asm.GetType("UserInfo");
                if (accountStateT == null || userInfoT == null) return;

                object ui = accountStateT.GetField("UserInfo", BindingFlags.Static | BindingFlags.Public).GetValue(null);
                if (ui == null) return;

                object curHero = accountStateT.GetProperty("CurrentHero", BindingFlags.Static | BindingFlags.Public).GetValue(null, null);
                if (curHero == null) return; // heroes not loaded yet -- nothing to reconcile

                long accountId = Convert.ToInt64(curHero.GetType().GetProperty("AccountId").GetValue(curHero, null));
                var idProp = userInfoT.GetProperty("Id");
                long uid = Convert.ToInt64(idProp.GetValue(ui, null));
                if (uid != accountId)
                {
                    idProp.SetValue(ui, accountId, null);
                    Debug.Log("[OfflinePatch] EnsureAccountIdentity: UserInfo.Id " + uid + " -> " + accountId
                        + " (match leader AccountId; fixes GetHeroViewByType/GetHeroIdByType -> inventory + hero switch)");
                }
            }
            catch (Exception ex) { Debug.Log("[OfflinePatch] EnsureAccountIdentity error: " + ex.Message); }
        }

        // Offline merchant purchase: deduct the item's price locally, grant the item
        // through the game's own AddGeneratedItems pipeline, persist, and fire the
        // shop's buy callback so the UI refreshes. Replaces the dead BuyItemOp round-trip.
        public static void BuyOffline(int itemId, object buyCallback)
        {
            Type alertT = null;
            Debug.Log("[OfflinePatch] BuyOffline: START itemId=" + itemId + " hasCallback=" + (buyCallback != null));
            try
            {
                var asm = Asm;
                if (asm == null) { Debug.Log("[OfflinePatch] BuyOffline: ABORT -- Assembly-CSharp not found"); return; }

                var accountStateT = asm.GetType("AccountState");
                var invDatabaseT = asm.GetType("InvDatabase");
                var fundsT = asm.GetType("Common.Types.Funds");
                var userInfoT = asm.GetType("UserInfo");
                var invGameItemT = asm.GetType("InvGameItem");
                var keysT = asm.GetType("Keys");
                var obsPrefsT = asm.GetType("CodeStage.AntiCheat.ObscuredTypes.ObscuredPrefs");
                alertT = asm.GetType("AlertManager");

                // baseItem = InvDatabase.Instance.GetItem(itemId)
                object invInstance = invDatabaseT.GetProperty("Instance", BindingFlags.Static | BindingFlags.Public).GetValue(null, null);
                Debug.Log("[OfflinePatch] BuyOffline: InvDatabase.Instance resolved=" + (invInstance != null));
                object baseItem = invDatabaseT.GetMethod("GetItem").Invoke(invInstance, new object[] { itemId });
                if (baseItem == null)
                {
                    Debug.Log("[OfflinePatch] BuyOffline: ABORT -- InvDatabase.GetItem(" + itemId + ") returned NULL (item id not in database)");
                    HideAlert(alertT);
                    return;
                }
                string itemName = null;
                try { itemName = (string)baseItem.GetType().GetProperty("Name").GetValue(baseItem, null); } catch { }
                Debug.Log("[OfflinePatch] BuyOffline: found baseItem id=" + itemId + " name=" + itemName);

                // price = baseItem.BuyPrice
                object price;
                try { price = baseItem.GetType().GetProperty("BuyPrice").GetValue(baseItem, null); }
                catch (Exception priceEx)
                {
                    Debug.Log("[OfflinePatch] BuyOffline: ABORT -- baseItem.BuyPrice THREW (likely uninitialized ItemHelper/Storage data): " + priceEx);
                    HideAlert(alertT);
                    return;
                }
                int pGold = FundsField(price, fundsT, "Gold");
                int pCrystal = FundsField(price, fundsT, "Crystal");
                int pTeeth = FundsField(price, fundsT, "Teeth");
                Debug.Log("[OfflinePatch] BuyOffline: price=" + pGold + "g/" + pCrystal + "c/" + pTeeth + "t"
                    + (pGold == 0 && pCrystal == 0 && pTeeth == 0 ? " (WARNING: all-zero price -- item's InvBaseItem.BuyPrice was likely cached before InvDatabase price sync ran)" : ""));

                // current funds
                object ui = accountStateT.GetField("UserInfo", BindingFlags.Static | BindingFlags.Public).GetValue(null);
                var fundsProp = userInfoT.GetProperty("Funds");
                object funds = fundsProp.GetValue(ui, null);
                int cGold = FundsField(funds, fundsT, "Gold");
                int cCrystal = FundsField(funds, fundsT, "Crystal");
                int cTeeth = FundsField(funds, fundsT, "Teeth");
                Debug.Log("[OfflinePatch] BuyOffline: current funds=" + cGold + "g/" + cCrystal + "c/" + cTeeth + "t");

                if (cGold < pGold || cCrystal < pCrystal || cTeeth < pTeeth)
                {
                    Debug.Log("[OfflinePatch] BuyOffline: ABORT -- insufficient funds (need " + pGold + "g/" + pCrystal + "c/" + pTeeth
                        + "t, have " + cGold + "g/" + cCrystal + "c/" + cTeeth + "t)");
                    HideAlert(alertT);
                    return;
                }

                // deduct: UserInfo.Funds = new Funds(g-p, c-p, t-p)
                object newFunds = Activator.CreateInstance(fundsT, new object[] { cGold - pGold, cCrystal - pCrystal, cTeeth - pTeeth });
                fundsProp.SetValue(ui, newFunds, null);
                Debug.Log("[OfflinePatch] BuyOffline: deducted -> new funds=" + (cGold - pGold) + "g/" + (cCrystal - pCrystal) + "c/" + (cTeeth - pTeeth) + "t");

                // grant: AddGeneratedItems({ InvGameItem.Create(itemId, defaultItemOrCount) })
                int count = (int)baseItem.GetType().GetField("defaultItemOrCount").GetValue(baseItem);
                var createM = invGameItemT.GetMethod("Create", BindingFlags.Static | BindingFlags.Public);
                object gameItem = createM.Invoke(null, new object[] { itemId, count });
                long newUid = -1;
                try { newUid = (long)invGameItemT.GetField("uid").GetValue(gameItem); } catch { }
                Debug.Log("[OfflinePatch] BuyOffline: created InvGameItem uid=" + newUid + " baseId=" + itemId + " count=" + count);

                Type listT = typeof(List<>).MakeGenericType(invGameItemT);
                IList list = (IList)Activator.CreateInstance(listT);
                list.Add(gameItem);

                var expTypeT = asm.GetType("ExperienceType");
                var addGen = accountStateT.GetMethod("AddGeneratedItems", BindingFlags.Static | BindingFlags.Public);
                addGen.Invoke(null, new object[] { list, Enum.ToObject(expTypeT, 0) });
                Debug.Log("[OfflinePatch] BuyOffline: AddGeneratedItems invoked");

                // VERIFY the item actually landed in the current hero's visible inventory; if
                // not (AddGeneratedItems silently no-ops for certain special baseItemIDs, e.g.
                // <0 currency/potion codes -- see AddGeneratedItems' own switch), force it into
                // the shared CommonItems bag directly so the purchase is never silently lost.
                try
                {
                    object curHero = accountStateT.GetProperty("CurrentHero", BindingFlags.Static | BindingFlags.Public).GetValue(null, null);
                    object heroInv = curHero != null ? curHero.GetType().GetProperty("HeroInventory").GetValue(curHero, null) : null;
                    bool registered = heroInv != null && HasItem(heroInv, itemId);
                    int itemsNow = heroInv != null ? CountItems(heroInv) : -1;
                    Debug.Log("[OfflinePatch] BuyOffline: VERIFY registered=" + registered + " itemsInInventoryNow=" + itemsNow);
                    if (!registered)
                    {
                        Debug.Log("[OfflinePatch] BuyOffline: item NOT found via HasItem after AddGeneratedItems -- forcing into CommonItems as fallback");
                        var commonField = accountStateT.GetField("CommonItems", BindingFlags.Static | BindingFlags.Public);
                        IList common = commonField.GetValue(null) as IList;
                        if (common != null && !ListHasUid(common, invGameItemT, newUid))
                        {
                            common.Add(gameItem);
                            Debug.Log("[OfflinePatch] BuyOffline: fallback CommonItems.Add succeeded, now registered=" + HasItem(heroInv, itemId));
                        }
                    }
                }
                catch (Exception verEx) { Debug.Log("[OfflinePatch] BuyOffline: verification step error: " + verEx); }

                // persist funds + potions
                var setIntM = keysT.GetMethod("SetInt", BindingFlags.Static | BindingFlags.Public, null, new Type[] { typeof(string), typeof(int) }, null);
                object f2 = fundsProp.GetValue(ui, null);
                setIntM.Invoke(null, new object[] { "offline_Gold", FundsField(f2, fundsT, "Gold") });
                setIntM.Invoke(null, new object[] { "offline_Crystal", FundsField(f2, fundsT, "Crystal") });
                setIntM.Invoke(null, new object[] { "offline_Teeth", FundsField(f2, fundsT, "Teeth") });
                PersistPotions(userInfoT, ui, setIntM);
                obsPrefsT.GetMethod("Save").Invoke(null, null);
                Debug.Log("[OfflinePatch] BuyOffline: persisted funds+potions to registry");
                PersistInventory();

                HideAlert(alertT);

                // fire the shop's callback so its UI refreshes (List<InvGameItem>)
                if (buyCallback != null)
                {
                    var invoke = buyCallback.GetType().GetMethod("Invoke");
                    if (invoke != null) { invoke.Invoke(buyCallback, new object[] { list }); Debug.Log("[OfflinePatch] BuyOffline: buyCallback invoked (UI refresh)"); }
                    else Debug.Log("[OfflinePatch] BuyOffline: buyCallback had no Invoke method (unexpected delegate type " + buyCallback.GetType() + ")");
                }
                else
                {
                    Debug.Log("[OfflinePatch] BuyOffline: buyCallback was NULL -- if this shop's UI relies on the callback to refresh, item won't visually appear until the screen reopens");
                }

                Debug.Log("[OfflinePatch] BuyOffline: DONE -- bought item " + itemId + " (" + itemName + ") x" + count + " for " + pGold + "g/" + pCrystal + "c/" + pTeeth + "t");
            }
            catch (Exception ex)
            {
                Debug.Log("[OfflinePatch] BuyOffline: EXCEPTION " + ex);
                HideAlert(alertT);
            }
        }

        // ===========================================================================
        // Server-exchange purchase (normal player mode). The game's OWN Inventory.BuyItem
        // now runs unmodified except for a dropped ShowLoadingAlert (see patcher): it fires
        // BuyItemOp.SendRequest -> LocalServer.Dispatch -> Handlers.BuyItem -> this method,
        // whose response routes back through the game's own OnBuyItemHandler(BuyItemResponse)
        // -- so AddGeneratedItems, purchase-quest completion, achievements and statistics all
        // run exactly as they would against a real server (BuyOffline did none of those).
        //
        // Responsibilities split (verified against Inventory.OnBuyItemHandler):
        //   * THIS method: validate + deduct funds + persist to the offline_* registry, then
        //     return the bought item serialized via Wire.ItemDict (code 175).
        //   * The client's OnBuyItemHandler: re-creates the InvGameItem from that dict and
        //     grants it via AccountState.AddGeneratedItems -- so this method must NOT grant it
        //     (would double-add).
        // rc==0 -> success (client runs OnBuyItemHandler); rc!=0 -> client runs OnBuyItemFail.
        // ===========================================================================
        public static void BuyItemServer(int itemId, out Dictionary<byte, object> respParams, out short rc)
        {
            respParams = new Dictionary<byte, object>();
            rc = 0;
            var asm = Asm;
            if (asm == null) { Debug.Log("[LocalServer] BuyItem: Assembly-CSharp not found"); rc = 1; return; }

            var accountStateT = asm.GetType("AccountState");
            var invDatabaseT = asm.GetType("InvDatabase");
            var fundsT = asm.GetType("Common.Types.Funds");
            var userInfoT = asm.GetType("UserInfo");
            var invGameItemT = asm.GetType("InvGameItem");
            var keysT = asm.GetType("Keys");
            var obsPrefsT = asm.GetType("CodeStage.AntiCheat.ObscuredTypes.ObscuredPrefs");

            object invInstance = invDatabaseT.GetProperty("Instance", BindingFlags.Static | BindingFlags.Public).GetValue(null, null);
            object baseItem = invInstance != null ? invDatabaseT.GetMethod("GetItem").Invoke(invInstance, new object[] { itemId }) : null;
            if (baseItem == null) { Debug.Log("[LocalServer] BuyItem: item " + itemId + " not in database -> fail"); rc = 1; return; }

            string itemName = null;
            try { itemName = (string)baseItem.GetType().GetProperty("Name").GetValue(baseItem, null); } catch { }

            object price = baseItem.GetType().GetProperty("BuyPrice").GetValue(baseItem, null);
            int pGold = FundsField(price, fundsT, "Gold"), pCrystal = FundsField(price, fundsT, "Crystal"), pTeeth = FundsField(price, fundsT, "Teeth");

            object ui = accountStateT.GetField("UserInfo", BindingFlags.Static | BindingFlags.Public).GetValue(null);
            var fundsProp = userInfoT.GetProperty("Funds");
            object funds = fundsProp.GetValue(ui, null);
            int cGold = FundsField(funds, fundsT, "Gold"), cCrystal = FundsField(funds, fundsT, "Crystal"), cTeeth = FundsField(funds, fundsT, "Teeth");

            if (cGold < pGold || cCrystal < pCrystal || cTeeth < pTeeth)
            {
                Debug.Log("[LocalServer] BuyItem: insufficient funds for " + itemName + " (need " + pGold + "g/" + pCrystal + "c/" + pTeeth
                    + "t, have " + cGold + "g/" + cCrystal + "c/" + cTeeth + "t) -> fail");
                rc = 1; return;
            }

            List<Dictionary<byte, object>> chestItems;
#if EEH_ANDROID
            // Gem tiers come from CraftHelper. The generic chest rows can contain gear IDs.
            if (Reflect.GetField(baseItem, GameTypes.InvBaseItemT, "slot").ToString() == "GemChest")
            {
                var gem = AndroidGemChest.Draw(pCrystal > 0, _rng);
                if (gem == null)
                {
                    Debug.LogWarning("[EEHAndroid] Gem chest has no eligible items: " + itemId);
                    rc = 1;
                    return;
                }
                chestItems = new List<Dictionary<byte, object>> { gem };
            }
            else
#endif
            {
                chestItems = TryGenerateChestItems(itemId, invGameItemT);
            }

            // deduct + persist to the offline_* registry (matches BuyOffline's proven path)
            object newFunds = Activator.CreateInstance(fundsT, new object[] { cGold - pGold, cCrystal - pCrystal, cTeeth - pTeeth });
            fundsProp.SetValue(ui, newFunds, null);
            var setIntM = keysT.GetMethod("SetInt", BindingFlags.Static | BindingFlags.Public, null, new Type[] { typeof(string), typeof(int) }, null);
            setIntM.Invoke(null, new object[] { "offline_Gold", cGold - pGold });
            setIntM.Invoke(null, new object[] { "offline_Crystal", cCrystal - pCrystal });
            setIntM.Invoke(null, new object[] { "offline_Teeth", cTeeth - pTeeth });
            try { PersistPotions(userInfoT, ui, setIntM); } catch { }
            try { obsPrefsT.GetMethod("Save").Invoke(null, null); } catch { }

            // A CHEST (BaseItemType maps to a ChestItemType) grants a RANDOM item from its pool
            // instead of the chest pseudo-item itself -- returning the chest item is why bought
            // chests never showed gear in inventory. Normal items fall through to the single-item path.
            if (chestItems != null && chestItems.Count > 0)
            {
                respParams[Wire.C_ListOfItem] = chestItems;
                Debug.Log("[LocalServer] BuyItem: opened chest " + itemName + " (id=" + itemId + ") -> granted "
                    + chestItems.Count + " item(s) for " + pGold + "g/" + pCrystal + "c/" + pTeeth + "t");
                return;
            }

            // serialize the bought item; the client's OnBuyItemHandler grants it via AddGeneratedItems
            int count = (int)baseItem.GetType().GetField("defaultItemOrCount").GetValue(baseItem);
            int grantId = itemId;
            // AddGeneratedItems credits potion counters only for the two single-potion IDs.
            switch (itemId)
            {
                case LifePotionBaseId:
                case ManaPotionBaseId:
                    if (count == 0)
                        count = 1;
                    break;
                case LifePotionFivePackId:
                case LifePotionTenPackId:
                    grantId = LifePotionBaseId;
                    count = itemId == LifePotionFivePackId ? 5 : 10;
                    break;
                case ManaPotionFivePackId:
                case ManaPotionTenPackId:
                    grantId = ManaPotionBaseId;
                    count = itemId == ManaPotionFivePackId ? 5 : 10;
                    break;
            }
            var createM = invGameItemT.GetMethod("Create", BindingFlags.Static | BindingFlags.Public);
            object gameItem = createM.Invoke(null, new object[] { grantId, count });
            respParams[Wire.C_ListOfItem] = new List<Dictionary<byte, object>> { Wire.ItemDict(gameItem) };

            Debug.Log("[LocalServer] BuyItem: sold " + itemName + " (id=" + itemId + ") x" + count + " for " + pGold + "g/" + pCrystal + "c/" + pTeeth
                + "t -> funds now " + (cGold - pGold) + "g/" + (cCrystal - pCrystal) + "c/" + (cTeeth - pTeeth) + "t (item granted by client OnBuyItemHandler)");
        }

        private static readonly System.Random _rng = new System.Random();

        // Chest generation for BuyItemServer. Maps the bought BaseItemType to a ChestItemType via
        // ItemHelper.Convert (private); if it IS a chest, picks a random item id from the chest's
        // pool (ChestGRSI.Items) and returns it serialized. Quality is implied by the chest tier's
        // own pool. Returns null for non-chest items (caller uses the single-item path).
        private static List<Dictionary<byte, object>> TryGenerateChestItems(int itemId, Type invGameItemT)
        {
            try
            {
                var itemHelperT = Reflect.FindType("ItemHelper");
                if (itemHelperT == null) return null;
                var baseItemTypeT = GameTypes.T("Common.Types.BaseItemType") ?? Reflect.FindType("BaseItemType");
                if (baseItemTypeT == null) return null;
                var convertM = itemHelperT.GetMethod("Convert", BindingFlags.Static | BindingFlags.NonPublic);
                var getStorageM = itemHelperT.GetMethod("GetStorageItem", BindingFlags.Static | BindingFlags.Public);
                if (convertM == null || getStorageM == null) return null;

                object chestType = convertM.Invoke(null, new object[] { Enum.ToObject(baseItemTypeT, itemId) }); // ChestItemType? -> null if not a chest
                if (chestType == null) return null;

                object chestGrsi = getStorageM.Invoke(null, new object[] { chestType });
                if (chestGrsi == null) return null;
                var itemsProp = chestGrsi.GetType().GetProperty("Items");
                int[] pool = itemsProp != null ? itemsProp.GetValue(chestGrsi, null) as int[] : null;
                if (pool == null || pool.Length == 0) return null;

                int pick = pool[_rng.Next(pool.Length)];
                var invDatabaseT = Asm.GetType("InvDatabase");
                object invInstance = invDatabaseT.GetProperty("Instance", BindingFlags.Static | BindingFlags.Public).GetValue(null, null);
                object pickedBase = invInstance != null ? invDatabaseT.GetMethod("GetItem").Invoke(invInstance, new object[] { pick }) : null;
                int pcount = 1;
                try { if (pickedBase != null) pcount = (int)pickedBase.GetType().GetField("defaultItemOrCount").GetValue(pickedBase); } catch { }
                if (pcount <= 0) pcount = 1;

                var createM = invGameItemT.GetMethod("Create", BindingFlags.Static | BindingFlags.Public);
                object gi = createM.Invoke(null, new object[] { pick, pcount });
                return new List<Dictionary<byte, object>> { Wire.ItemDict(gi) };
            }
            catch (Exception ex) { Debug.Log("[LocalServer] TryGenerateChestItems error: " + ex); return null; }
        }

#if EEH_ANDROID
        internal static Dictionary<byte, object> CreateDungeonSilverBagItem()
        {
            Type itemType = GameTypes.T("Common.Types.BaseItemType");
            int gearChest = Convert.ToInt32(Enum.Parse(itemType, "GearChestRegular"));
            var items = TryGenerateChestItems(gearChest, GameTypes.InvGameItemT);
            return items != null ? items[0] : AndroidSession.CreateMysteryBagItem();
        }
#endif

        // Diagnostic: logs how many items InvDatabase synced + a sample of resulting prices,
        // called right after InvDatabase.Instance's first-access price sync (see
        // Patch_InvDatabase_Instance_SyncPrices). Lets a future output_log.txt capture directly
        // confirm prices are populated at startup, or reveal a different root cause if any
        // sampled price is still all-zero / BuyPrice throws.
        public static void LogInvDatabaseSync(object invDbInstance)
        {
            try
            {
                var asm = Asm;
                if (asm == null || invDbInstance == null) { Debug.Log("[OfflinePatch] LogInvDatabaseSync: asm or instance null"); return; }

                var invDbT = invDbInstance.GetType();
                var itemsField = invDbT.GetField("items", BindingFlags.Instance | BindingFlags.Public);
                IList items = itemsField != null ? itemsField.GetValue(invDbInstance) as IList : null;
                if (items == null) { Debug.Log("[OfflinePatch] LogInvDatabaseSync: items list is null"); return; }

                var invBaseItemT = asm.GetType("InvBaseItem");
                var buyPriceProp = invBaseItemT.GetProperty("BuyPrice");
                var id16Field = invBaseItemT.GetField("id16");
                var nameField = invBaseItemT.GetField("name");

                var sb = new System.Text.StringBuilder();
                sb.Append("[OfflinePatch] LogInvDatabaseSync: synced ").Append(items.Count).Append(" items. Sample: ");
                int sampleCount = Math.Min(6, items.Count);
                for (int i = 0; i < sampleCount; i++)
                {
                    object item = items[i];
                    int id16 = id16Field != null ? (int)id16Field.GetValue(item) : -1;
                    string name = nameField != null ? (string)nameField.GetValue(item) : "?";
                    try
                    {
                        object price = buyPriceProp.GetValue(item, null);
                        sb.Append("[id=").Append(id16).Append(" name=").Append(name).Append(" price=").Append(price).Append("] ");
                    }
                    catch (Exception ex)
                    {
                        sb.Append("[id=").Append(id16).Append(" name=").Append(name).Append(" BuyPrice-THREW=").Append(ex.Message).Append("] ");
                    }
                }
                Debug.Log(sb.ToString());
            }
            catch (Exception ex)
            {
                Debug.Log("[OfflinePatch] LogInvDatabaseSync error: " + ex);
            }
        }

        // ROOT-CAUSE guard for the inventory-screen crash cascade. InvGameItem.CompareTo (the
        // IComparer used by every items.Sort() in UIInventory.OpenInventory AND UIInventory.Filter)
        // does `int num = (int)Hero.instance.heroView.Type;` UNCONDITIONALLY before the
        // `if (UIInventory.Instance != null) num = UIInventory.Instance.currentHeroType;` guard.
        // On any screen where Hero.instance is null / destroyed (shop, chest-items list, the
        // post-purchase "item bought" popup, etc.), that first line throws NullReferenceException
        // -> Sort throws -> OpenInventory/Filter abort half-initialized -> a cascade of downstream
        // NREs (GenericSlotContainer.ClearSlots, EquipmentSlot.RemoveItem) and the whole inventory
        // UI is dead, so bought items never render ("cannot get anything on inventory"). This
        // helper replaces ONLY that first unconditional load (the game's own subsequent
        // UIInventory.Instance override is left intact) with a fully null-safe equivalent: prefer
        // UIInventory.Instance.currentHeroType, else Hero.instance.heroView.Type, else 0. Returns
        // an int (the HeroType enum's underlying value) exactly like the code it replaces.
        public static int SafeSortHeroType()
        {
            try
            {
                var asm = Asm;
                if (asm == null) return 0;

                var uiInvT = asm.GetType("UIInventory");
                if (uiInvT != null)
                {
                    object uiInst = uiInvT.GetProperty("Instance", BindingFlags.Static | BindingFlags.Public).GetValue(null, null);
                    if (!IsUnityNull(uiInst))
                    {
                        object ct = uiInvT.GetField("currentHeroType").GetValue(uiInst);
                        return Convert.ToInt32(ct);
                    }
                }

                var heroT = asm.GetType("Hero");
                if (heroT != null)
                {
                    var instF = heroT.GetField("instance", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                    object hInst = instF != null ? instF.GetValue(null) : null;
                    if (!IsUnityNull(hInst))
                    {
                        object hv = null;
                        var hvF = heroT.GetField("heroView", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                        if (hvF != null) hv = hvF.GetValue(hInst);
                        if (hv == null)
                        {
                            var hvP = heroT.GetProperty("heroView", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                            if (hvP != null) hv = hvP.GetValue(hInst, null);
                        }
                        if (hv != null)
                        {
                            object type = hv.GetType().GetProperty("Type").GetValue(hv, null);
                            return Convert.ToInt32(type);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.Log("[OfflinePatch] SafeSortHeroType error (defaulting to 0): " + ex);
            }
            return 0;
        }

        // Unity's UnityEngine.Object overrides == so a destroyed object compares == null while its
        // C# reference is still non-null ("fake null"). A plain `obj == null` in reflection code
        // misses that, so route through the object's own op_Equality(null) when present.
        private static bool IsUnityNull(object obj)
        {
            if (obj == null) return true;
            try
            {
                var op = obj.GetType().GetMethod("op_Equality", new Type[] { obj.GetType(), obj.GetType() });
                if (op != null) return (bool)op.Invoke(null, new object[] { obj, null });
            }
            catch { }
            return false;
        }

        private static void PersistPotions(Type userInfoT, object ui, MethodInfo setIntM)
        {
            try
            {
                object hp = userInfoT.GetProperty("HealthPotions").GetValue(ui, null);
                object mp = userInfoT.GetProperty("ManaPotions").GetValue(ui, null);
                int hpv = ObscuredToInt(hp);
                int mpv = ObscuredToInt(mp);
                setIntM.Invoke(null, new object[] { "offline_HealthPotions", hpv });
                setIntM.Invoke(null, new object[] { "offline_ManaPotions", mpv });
            }
            catch { }
        }

        private static int ObscuredToInt(object obscured)
        {
            var t = obscured.GetType();
            var op = t.GetMethod("op_Implicit", new Type[] { t });
            return (int)op.Invoke(null, new object[] { obscured });
        }

        private static void HideAlert(Type alertT)
        {
            if (alertT == null) return;
            try { var m = alertT.GetMethod("HideAlert", BindingFlags.Static | BindingFlags.Public); if (m != null) m.Invoke(null, null); } catch { }
            try { var m = alertT.GetMethod("HideLoadingAlert", BindingFlags.Static | BindingFlags.Public); if (m != null) m.Invoke(null, null); } catch { }
        }
    
        // Offline tutorial fix: grant the starter defense scroll (item 37) that the
        // server would have pre-seeded on a fresh account. Hooked from
        // HomeTutorialScript.BoughtScroll() (the canonical "scroll bought" signal) so it
        // fires regardless of which shop-slot Confirm path the tutorial uses. Verbose
        // [OfflinePatch] logging makes the runtime state observable in output_log.txt.
        public static void GrantTutorialScroll()
        {
            try
            {
                var asm = Asm;
                if (asm == null) { Debug.Log("[OfflinePatch] GrantTutorialScroll: Assembly-CSharp not found"); return; }

                var accountStateT = asm.GetType("AccountState");
                var invGameItemT = asm.GetType("InvGameItem");
                var expTypeT = asm.GetType("ExperienceType");

                object curHero = accountStateT.GetProperty("CurrentHero", BindingFlags.Static | BindingFlags.Public).GetValue(null, null);
                if (curHero == null) { Debug.Log("[OfflinePatch] GrantTutorialScroll: CurrentHero == NULL (cannot grant)"); return; }

                object heroInv = curHero.GetType().GetProperty("HeroInventory").GetValue(curHero, null);

                // Idempotent: if the starter scroll is already in inventory, don't grant again.
                // GrantTutorialScroll is invoked from two hook points (ShopSlot.Confirm scroll
                // branch start AND HomeTutorialScript.BoughtScroll); only the first should add.
                if (HasItem(heroInv, 37))
                {
                    Debug.Log("[OfflinePatch] GrantTutorialScroll: item 37 already present, skipping");
                    return;
                }

                bool useCommon = false;
                try { var f = heroInv.GetType().GetField("useCommon", BindingFlags.Instance | BindingFlags.NonPublic); if (f != null) useCommon = (bool)f.GetValue(heroInv); } catch { }

                int before = CountItems(heroInv);

                // Build InvGameItem.Create(37, 1) and grant via the game's own pipeline.
                var createM = invGameItemT.GetMethod("Create", BindingFlags.Static | BindingFlags.Public);
                object gameItem = createM.Invoke(null, new object[] { 37, 1 });

                Type listT = typeof(List<>).MakeGenericType(invGameItemT);
                IList list = (IList)Activator.CreateInstance(listT);
                list.Add(gameItem);

                var addGen = accountStateT.GetMethod("AddGeneratedItems", BindingFlags.Static | BindingFlags.Public);
                addGen.Invoke(null, new object[] { list, Enum.ToObject(expTypeT, 0) });

                int after = CountItems(heroInv);
                bool found = HasItem(heroInv, 37);

                // Belt-and-suspenders: if the pipeline didn't land it in the leader's own
                // Items view, force it into the shared CommonItems list directly.
                if (!found)
                {
                    try
                    {
                        var commonField = accountStateT.GetField("CommonItems", BindingFlags.Static | BindingFlags.Public);
                        IList common = commonField.GetValue(null) as IList;
                        if (common != null) { common.Add(gameItem); found = HasItem(heroInv, 37); }
                    }
                    catch (Exception e2) { Debug.Log("[OfflinePatch] GrantTutorialScroll CommonItems fallback error: " + e2); }
                }

                Debug.Log("[OfflinePatch] GrantTutorialScroll: useCommon=" + useCommon + " itemsBefore=" + before + " itemsAfter=" + after + " has37=" + found);
            }
            catch (Exception ex)
            {
                Debug.Log("[OfflinePatch] GrantTutorialScroll error: " + ex);
            }
        }

        private static int CountItems(object heroInv)
        {
            try
            {
                var items = heroInv.GetType().GetProperty("Items").GetValue(heroInv, null) as IEnumerable;
                int n = 0; foreach (var it in items) n++; return n;
            }
            catch { return -1; }
        }

        private static bool HasItem(object heroInv, int baseItemID)
        {
            try
            {
                var items = heroInv.GetType().GetProperty("Items").GetValue(heroInv, null) as IEnumerable;
                foreach (var it in items)
                {
                    int bid = (int)it.GetType().GetProperty("baseItemID").GetValue(it, null);
                    if (bid == baseItemID) return true;
                }
            }
            catch { }
            return false;
        }

        private static bool ListHasUid(IList list, Type invGameItemT, long uid)
        {
            try
            {
                var uidField = invGameItemT.GetField("uid");
                foreach (var it in list)
                {
                    if ((long)uidField.GetValue(it) == uid) return true;
                }
            }
            catch { }
            return false;
        }

        // ===========================================================================
        // UIInventory.OpenInventory safe tail. The original code does:
        //   unit = Inventory.CreateDoll(GetHeroViewByType(currentHeroType), root3d.transform,
        //                                inventoryCam, new Vector3(0,-1.15f,2));
        //   UpdateStatsLabel();
        //   heroLabel.text = heroType.NameColored();
        // CreateDoll (3D doll instantiation) has been observed to throw NullReferenceException
        // in practice (both headless and windowed sessions). Because it throws BEFORE
        // UpdateStatsLabel() runs, the Attributes panel's labels are NEVER updated and keep
        // whatever placeholder text is baked into the NGUI prefab (observed as "1000" for
        // every stat). This replaces the method's tail (injected by the patcher at the
        // `unit != null` branch target) so a doll-creation failure no longer skips the stats
        // update: on failure we log the real exception (for root-cause diagnosis) and compute
        // the stat labels directly from the same storage-backed data UpdateStatsLabel would
        // have used (UnitStatsHelper.GetHeroStats + HeroInventory.CalculateStatsBonus), so the
        // Attributes panel always shows real numbers even if the 3D doll can't be created.
        // ===========================================================================
        public static void OpenInventoryTail(object uiInv, object heroTypeBoxed)
        {
            try
            {
                var asm = Asm;
                if (asm == null) { Debug.Log("[OfflinePatch] OpenInventoryTail: Assembly-CSharp not found"); return; }
                var uiInvT = uiInv.GetType();

                var accountStateT = asm.GetType("AccountState");
                var getHeroViewByType = accountStateT.GetMethod("GetHeroViewByType", BindingFlags.Static | BindingFlags.Public);
                object heroView = getHeroViewByType.Invoke(null, new object[] { heroTypeBoxed });

                object unit = null;
                if (heroView != null)
                {
                    try
                    {
                        var inventoryT = asm.GetType("Inventory");
                        MethodInfo createDollM = null;
                        foreach (var method in inventoryT.GetMethods(BindingFlags.Static | BindingFlags.Public))
                        {
                            if (method.Name != "CreateDoll") continue;
                            var parameters = method.GetParameters();
                            if (parameters.Length != 4 || parameters[0].ParameterType.Name != "HeroView") continue;
                            createDollM = method;
                            break;
                        }
                        if (createDollM == null) throw new MissingMethodException("Inventory.CreateDoll");

                        GameObject root3d = uiInvT.GetField("root3d").GetValue(uiInv) as GameObject;
                        Camera invCam = uiInvT.GetField("inventoryCam").GetValue(uiInv) as Camera;
                        Transform parent = (root3d != null) ? root3d.transform : null;
                        Vector3 pos = new Vector3(0f, -1.15f, 2f);

                        unit = createDollM.Invoke(null, new object[] { heroView, parent, invCam, pos });
                    }
                    catch (Exception ex)
                    {
                        Debug.Log("[OfflinePatch] UIInventory CreateDoll failed (doll display skipped, using computed stats): " + ex);
                    }
                }

                uiInvT.GetField("unit").SetValue(uiInv, unit);

                bool statsSet = false;
                if (unit != null)
                {
                    try
                    {
                        uiInvT.GetMethod("UpdateStatsLabel", BindingFlags.Instance | BindingFlags.Public).Invoke(uiInv, null);
                        statsSet = true;
                    }
                    catch (Exception ex)
                    {
                        Debug.Log("[OfflinePatch] UpdateStatsLabel (live doll) failed: " + ex);
                    }
                }
                if (!statsSet && heroView != null)
                {
                    try { SetStatsLabelsFallback(uiInv, uiInvT, asm, heroView, heroTypeBoxed); }
                    catch (Exception ex) { Debug.Log("[OfflinePatch] SetStatsLabelsFallback failed: " + ex); }
                }

                try
                {
                    var enumExtT = asm.GetType("EnumExtensions");
                    var nameColoredM = enumExtT.GetMethod("NameColored", BindingFlags.Static | BindingFlags.Public,
                        null, new Type[] { heroTypeBoxed.GetType() }, null);
                    string label = (string)nameColoredM.Invoke(null, new object[] { heroTypeBoxed });
                    object heroLabel = uiInvT.GetField("heroLabel").GetValue(uiInv);
                    if (heroLabel != null) heroLabel.GetType().GetProperty("text").SetValue(heroLabel, label, null);
                }
                catch (Exception ex)
                {
                    Debug.Log("[OfflinePatch] heroLabel set failed: " + ex);
                }
            }
            catch (Exception ex)
            {
                Debug.Log("[OfflinePatch] OpenInventoryTail error: " + ex);
            }
        }

        // Mirrors UIInventory.UpdateStatsLabel()'s output, but sources the 4 core stats from
        // UnitStatsHelper.GetHeroStats(heroType, level) directly (the same call a live
        // BaseUnit.GetCurrentStats would have made) instead of a doll instance, plus
        // level.text -- so it works with no 3D doll at all.
        private static void SetStatsLabelsFallback(object uiInv, Type uiInvT, Assembly asm, object heroView, object heroTypeBoxed)
        {
            var heroViewT = heroView.GetType();
            int level = (int)heroViewT.GetProperty("Level").GetValue(heroView, null);
            object heroInventory = heroViewT.GetProperty("HeroInventory").GetValue(heroView, null);

            var inventoryT = asm.GetType("Inventory");
            object statsBonus = inventoryT.GetMethod("CalculateStatsBonus", BindingFlags.Instance | BindingFlags.Public)
                .Invoke(heroInventory, null);
            Type statsBonusT = statsBonus.GetType();

            var unitStatsHelperT = asm.GetType("UnitStatsHelper");
            object unitStats = unitStatsHelperT.GetMethod("GetHeroStats", BindingFlags.Static | BindingFlags.Public)
                .Invoke(null, new object[] { heroTypeBoxed, (byte)level });
            Type unitStatsT = unitStats.GetType();

            var invStatT = asm.GetType("InvStat");
            var identifierT = invStatT.Assembly.GetType(invStatT.FullName + "+Identifier");
            var statToStringM = invStatT.GetMethod("StatToString", BindingFlags.Static | BindingFlags.Public);
            var getBonusStringM = invStatT.GetMethod("GetStatBonusString", BindingFlags.Static | BindingFlags.NonPublic);

            SetLabel(uiInvT, uiInv, "armor", BuildStatText(identifierT, "Armor",
                unitStatsT.GetField("Defense").GetValue(unitStats), statsBonusT.GetField("def").GetValue(statsBonus), statToStringM, getBonusStringM));
            SetLabel(uiInvT, uiInv, "damage", BuildStatText(identifierT, "Damage",
                unitStatsT.GetField("Strange").GetValue(unitStats), statsBonusT.GetField("str").GetValue(statsBonus), statToStringM, getBonusStringM));
            SetLabel(uiInvT, uiInv, "health", BuildStatText(identifierT, "Health",
                unitStatsT.GetField("Health").GetValue(unitStats), statsBonusT.GetField("hp").GetValue(statsBonus), statToStringM, getBonusStringM));
            SetLabel(uiInvT, uiInv, "mana", BuildStatText(identifierT, "Mana",
                unitStatsT.GetField("Mana").GetValue(unitStats), statsBonusT.GetField("mp").GetValue(statsBonus), statToStringM, getBonusStringM));
            SetLabel(uiInvT, uiInv, "level", level.ToString());
        }

        private static string BuildStatText(Type identifierT, string idName, object statValue, object bonusValue, MethodInfo statToStringM, MethodInfo getBonusStringM)
        {
            object idVal = Enum.Parse(identifierT, idName);
            string main = (string)statToStringM.Invoke(null, new object[] { idVal, Convert.ToSingle(statValue) });
            string bonus = (string)getBonusStringM.Invoke(null, new object[] { idVal, Convert.ToSingle(bonusValue) });
            return main + bonus;
        }

        private static void SetLabel(Type uiInvT, object uiInv, string fieldName, string text)
        {
            object label = uiInvT.GetField(fieldName).GetValue(uiInv);
            if (label == null) return;
            label.GetType().GetProperty("text").SetValue(label, text, null);
        }

        // ===========================================================================
        // Repairs a save made BEFORE the AccountState.AddExp GetPartyExp(exp) bugfix: party
        // heroes could have accumulated ~30% of the ENTIRE max-hero-level XP requirement per
        // level completion (using the wrong local variable), persisted into
        // offline_hero_exp_<hid>. The source bug is now fixed, but RestoreHeroExp (in
        // BaseGameManager.Awake) still restores whatever was ALREADY persisted -- so a
        // corrupted save stays corrupted forever without this repair. Invariant under CORRECT
        // game logic: a party member only ever earns FinishLevelHelper.GetPartyExp(leaderGain)
        // = 30% of the leader's OWN XP gain per mission, so cumulatively a non-leader hero's
        // Exp can never legitimately exceed the leader's Exp. Any hero that DOES exceed it can
        // only have gotten there via the bug; reset that hero's Exp to 0 (its accumulated total
        // is entirely bug artifact) and persist the correction so this only ever fires once per
        // affected hero. Runs every Awake (cheap, idempotent, no-op once corrected).
        // ===========================================================================
        // DISABLED: the "a party hero's Exp can never exceed the leader's" invariant only holds
        // while the leader never changes. Now that leader/party swaps are supported, a veteran
        // hero demoted from leader legitimately outranks a fresh leader -- the old clamp would
        // then wrongly ZERO that veteran's earned XP on the next scene load. The source bug it
        // repaired (AddExp GetPartyExp) is already fixed, so no new corruption occurs. No-op.
        public static void SanityClampPartyExp() { }

        // ===========================================================================
        // Party/leader persistence. BaseGameManager.Awake (offlineMode) RECREATES the 4
        // offline heroes with DEFAULT partyIds and re-runs SetLeader(default) on EVERY scene
        // load, so any leader change or party swap the player made in the lobby is wiped the
        // moment a mission scene loads. Persist both to the registry on change (hooked at
        // OnHeroSelectionConfirm + HeroData.ChangeParty) and re-apply after the Awake rebuild
        // (hooked right after EnsureAccountIdentity). Mirrors the proven hero-Exp persistence.
        // ===========================================================================
        private static bool _partyRestoreInProgress;

        public static void PersistPartyLeader()
        {
            if (_partyRestoreInProgress) return; // don't re-save the partial state mid-restore
            try
            {
                var asm = Asm;
                if (asm == null) return;
                var accountStateT = asm.GetType("AccountState");
                var heroDataT = asm.GetType("HeroData");
                var keysT = asm.GetType("Keys");
                var userInfoT = asm.GetType("UserInfo");

                var setIntM = keysT.GetMethod("SetInt", BindingFlags.Static | BindingFlags.Public, null, new Type[] { typeof(string), typeof(int) }, null);
                var partyIdsF = heroDataT.GetField("partyIds", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

                object ui = accountStateT.GetField("UserInfo", BindingFlags.Static | BindingFlags.Public).GetValue(null);
                long leaderHeroId = (long)userInfoT.GetProperty("HeroId").GetValue(ui, null);
                setIntM.Invoke(null, new object[] { "offline_leader", (int)leaderHeroId });

                // Ids 0-6 (Phase 5: the premium heroes 4-6 too). Existence is checked on the heroes
                // dict, NOT with GetHeroView: GetHeroView returns CurrentHero for a missing id, which
                // would save the leader's party under an absent hero's keys. An absent hero's keys
                // are left as they are, so its choices come back with it.
                int saved = 0;
                for (int hid = 0; hid <= CampaignRules.LastHeroId; hid++)
                {
                    object hero = HeroById(hid);
                    if (hero == null) continue;
                    var pids = partyIdsF.GetValue(hero) as Array;
                    int p0 = (pids != null && pids.Length > 0) ? Convert.ToInt32(pids.GetValue(0)) : -1;
                    int p1 = (pids != null && pids.Length > 1) ? Convert.ToInt32(pids.GetValue(1)) : -1;
                    setIntM.Invoke(null, new object[] { "offline_party_" + hid + "_0", p0 });
                    setIntM.Invoke(null, new object[] { "offline_party_" + hid + "_1", p1 });
                    saved++;
                }
                setIntM.Invoke(null, new object[] { "offline_party_saved", 1 });
                asm.GetType("CodeStage.AntiCheat.ObscuredTypes.ObscuredPrefs").GetMethod("Save").Invoke(null, null);
                Debug.Log("[OfflinePatch] PersistPartyLeader: leader=" + leaderHeroId + " + " + saved + " heroes' partyIds saved");
            }
            catch (Exception ex) { Debug.Log("[OfflinePatch] PersistPartyLeader error: " + ex); }
        }

        public static void RestorePartyLeader()
        {
            try
            {
                var asm = Asm;
                if (asm == null) return;
                var accountStateT = asm.GetType("AccountState");
                var heroDataT = asm.GetType("HeroData");
                var keysT = asm.GetType("Keys");

                var getIntM = keysT.GetMethod("GetInt", BindingFlags.Static | BindingFlags.Public, null, new Type[] { typeof(string), typeof(int) }, null);
                if ((int)getIntM.Invoke(null, new object[] { "offline_party_saved", 0 }) != 1) return; // nothing saved yet

                var changeParty = heroDataT.GetMethod("ChangeParty", BindingFlags.Instance | BindingFlags.Public);

                // Ids 0-6 (Phase 5). A hero, a party target or a leader that does not exist in the
                // heroes dict (an unearned premium hero, or UnlockAll switched off) is skipped, so
                // Awake's default stays; GetHeroView is not used for the check (it returns
                // CurrentHero for a missing id).
                _partyRestoreInProgress = true;
                var skipped = new System.Text.StringBuilder();
                for (int hid = 0; hid <= CampaignRules.LastHeroId; hid++)
                {
                    object hero = HeroById(hid);
                    if (hero == null) continue;
                    int p0 = (int)getIntM.Invoke(null, new object[] { "offline_party_" + hid + "_0", -1 });
                    int p1 = (int)getIntM.Invoke(null, new object[] { "offline_party_" + hid + "_1", -1 });
                    if (p0 >= 0 && HeroById(p0) != null) changeParty.Invoke(hero, new object[] { 0, (long)p0 });
                    else if (p0 >= 0) skipped.Append(" h").Append(hid).Append(".0->").Append(p0);
                    if (p1 >= 0 && HeroById(p1) != null) changeParty.Invoke(hero, new object[] { 1, (long)p1 });
                    else if (p1 >= 0) skipped.Append(" h").Append(hid).Append(".1->").Append(p1);
                }

                int leader = (int)getIntM.Invoke(null, new object[] { "offline_leader", -1 });
                bool leaderOk = leader >= 0 && leader <= CampaignRules.LastHeroId && HeroById(leader) != null;
                if (leaderOk)
                    accountStateT.GetMethod("SetLeader", BindingFlags.Static | BindingFlags.Public).Invoke(null, new object[] { (long)leader });
                Debug.Log("[OfflinePatch] RestorePartyLeader: leader=" + leader + (leaderOk ? "" : " (absent: Awake default kept)")
                    + " + party restored from registry" + (skipped.Length > 0 ? "; skipped absent targets:" + skipped : ""));
            }
            catch (Exception ex) { Debug.Log("[OfflinePatch] RestorePartyLeader error: " + ex); }
            finally { _partyRestoreInProgress = false; }
        }

        // ===========================================================================
        // Exp self-test (diagnostic, flag-gated by <root>/exp_selftest.flag). Directly JITs
        // and runs the patched private AccountState.AddExp(ref int, ExperienceType, out
        // HeroData) in the REAL Mono runtime -- the method that carried invalid IL and
        // silently froze all exp for days. A structural IL check + a clean boot cannot prove
        // this method executes, because AddExp is never reached during boot; that exact gap
        // let the bug ship. Grants +100 exp to the LEADER (non-Mission type -> AddExp returns
        // before the party loop, which would deref the empty Hero.party at the hub), logs the
        // before/after delta, then resets FakeExp directly (RollbackExp is a no-op offline) so
        // nothing persists. Returns false if heroes aren't restored yet so the caller can retry.
        // ===========================================================================
        public static bool ExpSelfTest()
        {
            try
            {
                var asm = Asm;
                if (asm == null) return false;
                var accountStateT = asm.GetType("AccountState");
                if (accountStateT == null) return false;
                object curHero = accountStateT.GetProperty("CurrentHero", BindingFlags.Static | BindingFlags.Public).GetValue(null, null);
                if (curHero == null) return false; // heroes not restored yet -> caller retries
                var heroT = curHero.GetType();
                var expProp = heroT.GetProperty("Exp");
                var partyProp = heroT.GetProperty("Party");
                // Non-Mission: AddExp credits the leader then returns at "if (type != Mission)"
                // BEFORE the party loop (which derefs Hero.party[..].unit, unpopulated at the hub).
                // JIT is per-method, so invalid IL anywhere in AddExp still throws on this first call.
                object expType = Enum.Parse(asm.GetType("ExperienceType"), "None");

                Func<int> leaderExp = delegate { return Convert.ToInt32(expProp.GetValue(curHero, null)); };
                Func<string> partyExps = delegate
                {
                    var sb = new System.Text.StringBuilder();
                    var party = partyProp != null ? partyProp.GetValue(curHero, null) as System.Collections.IEnumerable : null;
                    int i = 0;
                    if (party != null) foreach (var hv in party)
                        sb.Append("h").Append(i++).Append("=").Append(hv == null ? -1 : Convert.ToInt32(hv.GetType().GetProperty("Exp").GetValue(hv, null))).Append(" ");
                    return sb.ToString().Trim();
                };

                int lb = leaderExp(); string pb = partyExps();
                int la = lb; string pa = pb;

                // Invoke the exact patched private method directly (no UpdateExp UI side effects).
                var addExp = accountStateT.GetMethod("AddExp", BindingFlags.Static | BindingFlags.NonPublic);
                if (addExp == null) { Debug.Log("[ExpSelfTest] AddExp not found"); return true; }
                try
                {
                    addExp.Invoke(null, new object[] { 100, expType, null }); // ref int amount, ExperienceType, out HeroData
                    la = leaderExp(); pa = partyExps();
                }
                finally
                {
                    // Undo this test's +100. RollbackExp is patched to a no-op offline (Program.cs
                    // Patch_AccountState_RollbackExp clears its body so ShowTeleport's native XP credit
                    // isn't undone), so reset the FakeExp field directly on leader + party -- else the
                    // in-memory +100 would be banked on the next real level (ShowTeleport: LootedExp -
                    // FakeExp; PersistHeroExp then saves it).
                    ResetFakeExpOf(curHero);
                }
                int lr = leaderExp();

                Debug.Log("[ExpSelfTest] AddExp executed, NO InvalidProgramException. leader Exp " + lb + " -> " + la
                    + " (+" + (la - lb) + ", rolled back to " + lr + "); party [" + pb + "] -> [" + pa + "]");
                return true;
            }
            catch (Exception ex) { Debug.Log("[ExpSelfTest] FAILED: " + ex); return true; }
        }

        // ===========================================================================
        // Compensatory exp grant (one-shot, flag-gated by <root>/exp_grant.flag). The exp-
        // freeze bug (invalid IL in AddExp) denied progression for days; this restores lost
        // ground by writing the PERSISTED store directly: set_Exp (which zeroes FakeExp and
        // resets _cacheLevel, so Level recomputes as ExpHelper.Calc(Exp).level) + the same
        // offline_hero_exp_<hid> key SendResult persists under. NEVER via AddExp/FakeExp, which
        // would arm the ShowTeleport (LootedExp - FakeExp) trap and eat the next real mission.
        // Enumerates hid 0..3 via GetHeroView (NOT CurrentHero.Party, lazily empty at the hub);
        // leader (UserInfo.HeroId) gets the full grant, the rest 30% (the game's own
        // FinishLevelHelper.GetPartyExp ratio).
        // SAFETY (single-shot, never compounding): an in-process _granted guard plus deleting
        // the flag file FIRST -- if the delete throws (locked), bail WITHOUT crediting rather
        // than risk re-crediting every retry tick. Under-granting is trivially re-runnable;
        // over-granting into the real save is not.
        // Flag content: a single integer G (additive leader grant) OR "abs:v0,v1,v2,v3" to set
        // each hid's exp to an exact value (used to revert/adjust a prior grant).
        // Returns false while heroes aren't restored yet (caller retries), true once resolved.
        // ===========================================================================
        private static bool _grantApplied;
        public static bool ExpGrant()
        {
            try
            {
                if (_grantApplied) return true;
                string root = Path.GetDirectoryName(Application.dataPath);
                string flag = root != null ? Path.Combine(root, "exp_grant.flag") : null;
                if (flag == null || !File.Exists(flag)) return true; // nothing to do
                string spec = "";
                try { spec = File.ReadAllText(flag).Trim(); } catch { }

                var asm = Asm;
                if (asm == null) return false;
                var accountStateT = asm.GetType("AccountState");
                var heroDataT = asm.GetType("HeroData");
                var userInfoT = asm.GetType("UserInfo");
                var keysT = asm.GetType("Keys");
                if (accountStateT == null || heroDataT == null || userInfoT == null || keysT == null) return false;

                object ui = accountStateT.GetField("UserInfo", BindingFlags.Static | BindingFlags.Public).GetValue(null);
                if (ui == null) return false; // not ready -> retry (flag kept)
                long leaderHeroId = (long)userInfoT.GetProperty("HeroId").GetValue(ui, null);

                var getHeroView = accountStateT.GetMethod("GetHeroView", BindingFlags.Static | BindingFlags.Public);
                object[] heroes = new object[4];
                for (int hid = 0; hid < 4; hid++)
                {
                    heroes[hid] = getHeroView.Invoke(null, new object[] { (long)hid });
                    if (heroes[hid] == null) return false; // heroes not restored yet -> retry (flag kept)
                }

                // Resolve every reflection member the credit+persist needs BEFORE consuming the
                // flag -- if any is unexpectedly null, return false (retry, flag kept) rather than
                // delete-then-NRE into a partial, unpersisted grant.
                var setIntM = keysT.GetMethod("SetInt", BindingFlags.Static | BindingFlags.Public, null, new Type[] { typeof(string), typeof(int) }, null);
                var expProp = heroDataT.GetProperty("Exp");
                var typeProp = heroDataT.GetProperty("Type");
                var levelProp = heroDataT.GetProperty("Level");
                var obsPrefsT = asm.GetType("CodeStage.AntiCheat.ObscuredTypes.ObscuredPrefs");
                var saveM = obsPrefsT != null ? obsPrefsT.GetMethod("Save") : null;
                if (setIntM == null || expProp == null || saveM == null) return false;

                // Parse + validate BEFORE consuming the flag.
                bool abs = spec.StartsWith("abs:") || spec.StartsWith("absforce:");
                bool absForce = spec.StartsWith("absforce:");
                int[] absVals = null;
                bool[] absSet = null;   // which hids the abs-spec actually addresses
                int g = 0;
                if (abs)
                {
                    // Comma list, one field per hid 0..3. An EMPTY or unparseable field means
                    // "leave this hero untouched" -- NOT zero -- so "abs:,,62797,62797" edits only
                    // Archer + Mage. abs: refuses to LOWER a hero (guards stale values); use
                    // "absforce:" to allow a deliberate decrease (e.g. reverting an overshoot).
                    var parts = spec.Substring(spec.IndexOf(':') + 1).Split(',');
                    absVals = new int[4];
                    absSet = new bool[4];
                    for (int i = 0; i < 4 && i < parts.Length; i++)
                    {
                        int v;
                        if (int.TryParse(parts[i].Trim(), out v)) { absVals[i] = v; absSet[i] = true; }
                    }
                }
                else if (!int.TryParse(spec, out g) || g == 0)
                {
                    try { File.Delete(flag); } catch { }
                    _grantApplied = true;
                    Debug.Log("[ExpGrant] flag empty/invalid ('" + spec + "') -> no grant, flag consumed");
                    return true;
                }

                // CONSUME FIRST: delete the flag before crediting. If it can't be removed, bail
                // WITHOUT touching exp -- never risk a compounding grant on the next retry tick.
                try { File.Delete(flag); }
                catch (Exception dex) { Debug.Log("[ExpGrant] could not consume flag (" + dex.Message + ") -> NOT crediting; will retry next launch"); return true; }
                _grantApplied = true;

                double share = g * 0.3;
                int party = abs ? 0 : (int)(share >= 0 ? Math.Floor(share + 0.5) : Math.Ceiling(share - 0.5));
                var sb = new System.Text.StringBuilder();
                sb.Append("[ExpGrant] ").Append(abs ? (absForce ? "absforce-set" : "abs-set") : ("leader+" + g + " / party+" + party)).Append(" leaderHid=").Append(leaderHeroId);
                for (int hid = 0; hid < 4; hid++)
                {
                    object hero = heroes[hid];
                    int cur = (int)expProp.GetValue(hero, null);
                    int target;
                    if (abs)
                    {
                        if (!absSet[hid]) { sb.Append(" | h").Append(hid).Append(" untouched"); continue; }
                        target = absVals[hid];
                        if (target < cur && !absForce) { sb.Append(" | h").Append(hid).Append(" REFUSED-lower ").Append(cur).Append("->").Append(target).Append(" (use absforce:)"); continue; }
                    }
                    else target = cur + (hid == (int)leaderHeroId ? g : party);
                    if (target < 0) target = 0;
                    expProp.SetValue(hero, target, null);   // sets exp, FakeExp=0, _cacheLevel=-1
                    setIntM.Invoke(null, new object[] { "offline_hero_exp_" + hid, target });
                    sb.Append(" | h").Append(hid).Append("(").Append(typeProp.GetValue(hero, null)).Append(hid == (int)leaderHeroId ? "*" : "").Append(") ")
                      .Append(cur).Append("->").Append(target).Append(" L=").Append(levelProp.GetValue(hero, null));
                }
                saveM.Invoke(null, null);
                sb.Append(" | persisted + flag consumed");
                Debug.Log(sb.ToString());
                return true;
            }
            catch (Exception ex) { Debug.Log("[ExpGrant] error: " + ex); return true; }
        }


        // ===========================================================================
        // Inventory persistence. Purchased/looted gear lives in AccountState.CommonItems
        // (shared pocket list) + each hero's Inventory.items (equipped/hero-specific).
        // BaseGameManager.Awake WIPES CommonItems (new List) and recreates the 4 heroes
        // with only default gear on EVERY scene load, so without this every bought/looted
        // item vanishes on quit. Serialize to Keys strings (item = baseId,slot,level,uid)
        // and restore after the Awake recreation. Item (de)serialization mirrors the
        // game's own ItemResponseData wire codes: 185=uid,184=baseId,183=slot,182=level.
        // ===========================================================================
        private static string SerializeItems(System.Collections.IEnumerable items, ref long maxUid)
        {
            var sb = new System.Text.StringBuilder();
            if (items == null) return "";
            foreach (var it in items)
            {
                if (it == null) continue;
                var itT = it.GetType();
                long uid = (long)itT.GetField("uid").GetValue(it);
                int baseId = (int)itT.GetProperty("baseItemID").GetValue(it, null);
                int slot = Convert.ToInt32(itT.GetField("slot").GetValue(it));
                int lvl = (int)itT.GetProperty("ItemLevelOrCount").GetValue(it, null);
                if (uid > maxUid) maxUid = uid;
                sb.Append(baseId).Append(',').Append(slot).Append(',').Append(lvl).Append(',').Append(uid).Append(';');
            }
            return sb.ToString();
        }

        private static List<Dictionary<byte, object>> ParseItems(string s)
        {
            var list = new List<Dictionary<byte, object>>();
            if (string.IsNullOrEmpty(s)) return list;
            foreach (var entry in s.Split(';'))
            {
                if (entry.Length == 0) continue;
                var f = entry.Split(',');
                if (f.Length < 4) continue;
                var d = new Dictionary<byte, object>();
                d[(byte)184] = int.Parse(f[0]);        // baseItemID
                d[(byte)183] = (byte)int.Parse(f[1]);  // slot (EquippedSlotType)
                d[(byte)182] = int.Parse(f[2]);        // ItemLevelOrCount
                d[(byte)185] = long.Parse(f[3]);       // uid
                list.Add(d);
            }
            return list;
        }

        // Suppress inventory persistence while BaseGameManager.Awake recreates heroes:
        // CreateNewHero -> AddDefaultItem -> EquipItem fires the persist hook and would
        // overwrite the save with default-only gear BEFORE RestoreInventory runs. Set
        // false at Awake entry, true once RestoreInventory finishes.
        private static bool _inventoryReady;

        // Persist the OUTGOING scene's full inventory BEFORE the game wipes it, then
        // suppress persistence during the CreateNewHero default-gear churn that follows.
        // RestoreInventory (end of Awake) reloads this exact snapshot, so items gained in
        // the previous scene (buys, magicbox, dungeon loot) always survive the transition.
        public static void BeginInventoryLoad() { try { PersistInventory(); } catch { } _inventoryReady = false; }

        public static void PersistInventory()
        {
            if (_partyRestoreInProgress || !_inventoryReady) return;
            try
            {
                var asm = Asm;
                if (asm == null) return;
                var accountStateT = asm.GetType("AccountState");
                var keysT = asm.GetType("Keys");
                var setStringM = keysT.GetMethod("SetString", BindingFlags.Static | BindingFlags.Public, null, new Type[] { typeof(string), typeof(string) }, null);
                var setIntM = keysT.GetMethod("SetInt", BindingFlags.Static | BindingFlags.Public, null, new Type[] { typeof(string), typeof(int) }, null);
                var getMyHeroes = accountStateT.GetMethod("GetMyHeroes", BindingFlags.Static | BindingFlags.Public);

                long maxUid = 0;
                var commonItems = accountStateT.GetField("CommonItems", BindingFlags.Static | BindingFlags.Public).GetValue(null) as System.Collections.IEnumerable;
                setStringM.Invoke(null, new object[] { "offline_inv_common", SerializeItems(commonItems, ref maxUid) });
                var myHeroes = getMyHeroes.Invoke(null, null) as System.Collections.IEnumerable;
                foreach (var hero in myHeroes)
                {
                    if (hero == null) continue;
                    long hid = Convert.ToInt64(hero.GetType().GetProperty("Id").GetValue(hero, null));
                    object inv = hero.GetType().GetProperty("HeroInventory").GetValue(hero, null);
                    if (inv == null) continue;
                    var equiped = inv.GetType().GetProperty("Equiped").GetValue(inv, null) as System.Collections.IEnumerable;
                    setStringM.Invoke(null, new object[] { "offline_inv_hero_" + hid, SerializeItems(equiped, ref maxUid) });
                }
                // Never lower the uid counter (Phase 5): the stored items of a premium hero that is
                // absent this session (offline_inv_hero_4..6, untouched above) still hold their uids,
                // and RestoreInventory only ever RAISES InvGameItem.lastUid to this value.
                var getIntM = keysT.GetMethod("GetInt", BindingFlags.Static | BindingFlags.Public, null, new Type[] { typeof(string), typeof(int) }, null);
                long storedUid = (int)getIntM.Invoke(null, new object[] { "offline_inv_uid", 0 });
                maxUid = CampaignRules.RaisedUid(storedUid, maxUid);
                setIntM.Invoke(null, new object[] { "offline_inv_uid", (int)maxUid });
                setStringM.Invoke(null, new object[] { "offline_inv_saved", "1" });
                asm.GetType("CodeStage.AntiCheat.ObscuredTypes.ObscuredPrefs").GetMethod("Save").Invoke(null, null);
                Debug.Log("[OfflinePatch] PersistInventory: saved (common+heroes, maxUid=" + maxUid + ")");
            }
            catch (Exception ex) { Debug.Log("[OfflinePatch] PersistInventory error: " + ex); }
        }

        public static void RestoreInventory()
        {
            try
            {
                var asm = Asm;
                if (asm == null) return;
                var accountStateT = asm.GetType("AccountState");
                var keysT = asm.GetType("Keys");
                var getStringM = keysT.GetMethod("GetString", BindingFlags.Static | BindingFlags.Public, null, new Type[] { typeof(string), typeof(string) }, null);
                var getIntM = keysT.GetMethod("GetInt", BindingFlags.Static | BindingFlags.Public, null, new Type[] { typeof(string), typeof(int) }, null);
                if ((string)getStringM.Invoke(null, new object[] { "offline_inv_saved", "" }) != "1") return;

                var itemResponseDataT = asm.GetType("ItemResponseData");
                var deserToItems = itemResponseDataT.GetMethod("DeserializeToGameItems", BindingFlags.Static | BindingFlags.Public);
                var getMyHeroes = accountStateT.GetMethod("GetMyHeroes", BindingFlags.Static | BindingFlags.Public);

                // shared pocket items
                object commonItems = accountStateT.GetField("CommonItems", BindingFlags.Static | BindingFlags.Public).GetValue(null);
                if (commonItems != null)
                {
                    string cs = (string)getStringM.Invoke(null, new object[] { "offline_inv_common", "" });
                    object gi = deserToItems.Invoke(null, new object[] { ParseItems(cs) });
                    commonItems.GetType().GetMethod("Clear").Invoke(commonItems, null);
                    commonItems.GetType().GetMethod("AddRange").Invoke(commonItems, new object[] { gi });
                }

                // per-hero equipped/hero-specific items: swap the Inventory.items list wholesale
                // (CreateNewHero already re-added the defaults; the saved list supersedes them).
                var myHeroes = getMyHeroes.Invoke(null, null) as System.Collections.IEnumerable;
                foreach (var hero in myHeroes)
                {
                    if (hero == null) continue;
                    RestoreHeroItems(hero, getStringM, deserToItems);
                }

                // advance the uid counter past every restored uid so freshly-bought items
                // never collide with a restored one (RemoveItem/EquipItem match by uid).
                int savedUid = (int)getIntM.Invoke(null, new object[] { "offline_inv_uid", 0 });
                var lastUidF = itemResponseDataT.Assembly.GetType("InvGameItem").GetField("lastUid", BindingFlags.Static | BindingFlags.NonPublic);
                if (lastUidF != null) { long cur = Convert.ToInt64(lastUidF.GetValue(null)); if (savedUid > cur) lastUidF.SetValue(null, (long)savedUid); }
                Debug.Log("[OfflinePatch] RestoreInventory: items restored from registry");
            }
            catch (Exception ex) { Debug.Log("[OfflinePatch] RestoreInventory error: " + ex); }
            finally { _inventoryReady = true; }
        }

        // One hero's equipped/hero-specific items from offline_inv_hero_<id>: swaps the
        // Inventory.items list wholesale (CreateNewHero already re-added the defaults; the saved
        // list supersedes them). Nothing saved for that id -> the hero keeps what it has. Used by
        // RestoreInventory for every hero, and by EnsurePremiumHero for a hero created mid-session.
        private static void RestoreHeroItems(object hero, MethodInfo getStringM, MethodInfo deserToItems)
        {
            long hid = Convert.ToInt64(hero.GetType().GetProperty("Id").GetValue(hero, null));
            object inv = hero.GetType().GetProperty("HeroInventory").GetValue(hero, null);
            if (inv == null) return;
            string hs = (string)getStringM.Invoke(null, new object[] { "offline_inv_hero_" + hid, "" });
            if (string.IsNullOrEmpty(hs)) return;
            object gi = deserToItems.Invoke(null, new object[] { ParseItems(hs) });
            var itemsF = inv.GetType().GetField("items", BindingFlags.Instance | BindingFlags.NonPublic);
            if (itemsF != null) itemsF.SetValue(inv, gi);
        }

        // ===========================================================================
        // Change-leader from a hero PROFILE screen (Aishe -> hero -> profile -> change
        // leader). The stock button routes to the MainMenu ChooseLeader carousel, which
        // never shows offline (HeroTypeChosen==true), so the leader never changed. Set
        // the viewed hero as leader directly, persist, and reload so it takes effect.
        // `heroView` is UIProfile.heroView (the hero whose profile is open).
        // ===========================================================================
        public static void ChangeLeaderToProfileHero(object heroView)
        {
            try
            {
                var asm = Asm;
                if (asm == null || heroView == null) return;
                var accountStateT = asm.GetType("AccountState");
                object heroTypeVal = heroView.GetType().GetProperty("Type").GetValue(heroView, null);
                var getHeroIdByType = accountStateT.GetMethod("GetHeroIdByType", BindingFlags.Static | BindingFlags.Public);
                long id = Convert.ToInt64(getHeroIdByType.Invoke(null, new object[] { heroTypeVal }));
                if (id >= 0)
                {
                    accountStateT.GetMethod("SetLeader", BindingFlags.Static | BindingFlags.Public).Invoke(null, new object[] { id });
                    PersistPartyLeader();
                    Debug.Log("[OfflinePatch] ChangeLeaderToProfileHero: leader=" + id);
                }
                else { Debug.Log("[OfflinePatch] ChangeLeaderToProfileHero: hero not owned, ignored"); }
                bool isCastle = false;
                try { isCastle = (bool)accountStateT.GetProperty("isCastle", BindingFlags.Static | BindingFlags.Public).GetValue(null, null); } catch { }
                var sceneLoaderT = asm.GetType("SceneLoader");
                var loadScene = sceneLoaderT.GetMethod("LoadScene", BindingFlags.Static | BindingFlags.Public, null, new Type[] { typeof(string), typeof(bool) }, null);
                string scene = isCastle ? "Castle" : "HomeScene";
                if (loadScene != null) loadScene.Invoke(null, new object[] { scene, true });
                else UnityEngine.Application.LoadLevel(scene); // fallback: force a real reload so the new leader shows
            }
            catch (Exception ex) { Debug.Log("[OfflinePatch] ChangeLeaderToProfileHero error: " + ex); }
        }

        // ===========================================================================
        // Populate the offline quest board. AccountState.ServerQuests (daily/story/level
        // quests) is never seeded offline (the UserInfo op that fills it is patched out and
        // those quests have no client-side definitions), so only the 19 client-defined LOCAL
        // (onboarding) quests can appear. AccountState.UpdateLocalQuests() rebuilds that list
        // from LocalQuestsBase templates, but nothing calls it at boot -> the board is empty
        // until a level-up. Call it once on boot so available local quests show + are claimable.
        // ===========================================================================
        public static void PopulateLocalQuests() => PopulateLocalQuests(true);

        internal static void PopulateLocalQuests(bool notify)
        {
            try
            {
                var asm = Asm;
                if (asm == null) return;
                var m = asm.GetType("AccountState").GetMethod("UpdateLocalQuests", BindingFlags.Static | BindingFlags.Public);
                if (m != null) { m.Invoke(null, new object[] { notify }); Debug.Log("[OfflinePatch] PopulateLocalQuests: refreshed local quest list"); }
            }
            catch (Exception ex) { Debug.Log("[OfflinePatch] PopulateLocalQuests error: " + ex); }
        }

        // Boot restore of the 64-bit local-quest mask (persisted by GameTypes.PersistQuestMask
        // as two int keys). MUST run before PopulateLocalQuests so restored Accepted/Completed/
        // Rewarded states show correctly -- fixes claimed quests reopening on restart.
        public static void RestoreQuestMask()
        {
            try
            {
                long mask = GameTypes.LoadQuestMask();
                object ui = GameTypes.GetUserInfo();
                var prop = Reflect.Prop(GameTypes.UserInfoT, "LocalQuestStatus");
                prop.SetValue(ui, Reflect.Obscure(prop.PropertyType, mask), null);
                Debug.Log("[OfflinePatch] RestoreQuestMask: LocalQuestStatus=" + mask);
            }
            catch (Exception ex) { Debug.Log("[OfflinePatch] RestoreQuestMask error: " + ex); }
        }

        // ===========================================================================
        // Item 4 -- repeated-mission exp. FinishLevelHelper.GetFullExp gives a first-clear
        // bonus (isFirstTime); a REPLAY (isFirstTime==false) gets only base mob exp, which
        // scales down as the hero out-levels the mission. Triple the repeat exp -- only while the
        // Phase 5 switch Flags.RepeatExpBonusKey is on (IL unchanged, pattern D); off = x1, the
        // original. Called from GetFullExp's injected tail, so it never throws.
        // ===========================================================================
        public static int RepeatExpBonus(int exp, bool isFirstTime)
        {
            try { return (!isFirstTime && Flags.On(Flags.RepeatExpBonusKey)) ? exp * 3 : exp; }
            catch { return exp; }
        }

        // ===========================================================================
        // Item 2 -- revive/respawn crystal. LevelProgress.UseRevive only tracked the cost in
        // the cosmetic PaidForRevive counter; UserInfo.Funds.Crystal was never actually
        // reduced or persisted, so gems "came back" at the lobby. Charge + persist the real
        // crystal here (called from UseRevive's paid path with the post-increment ReviveCount).
        // Incremental cost of revive #rc == ReviveHelper.GetFunds(rc-1).Crystal == 3*2^(rc-1).
        // ===========================================================================
        public static void PayReviveFor(object levelProgress)
        {
            try
            {
                if (levelProgress == null) return;
                var rcF = levelProgress.GetType().GetField("ReviveCount");
                if (rcF == null) return;
                int rc = Convert.ToInt32(rcF.GetValue(levelProgress));
                if (rc <= 0) return;
                int cost = 3 * (1 << (rc - 1));
                object ui = GameTypes.GetUserInfo();
                object f = GameTypes.GetFunds(ui);
                int nc = Math.Max(0, GameTypes.FundsCrystal(f) - cost);
                object nf = GameTypes.NewFunds(GameTypes.FundsGold(f), nc, GameTypes.FundsTeeth(f));
                GameTypes.SetFunds(ui, nf);
                GameTypes.PersistFunds(nf);
                Debug.Log("[OfflinePatch] PayRevive: -" + cost + " crystal (revive #" + rc + ")");
            }
            catch (Exception ex) { Debug.Log("[OfflinePatch] PayRevive error: " + ex); }
        }

        // Real persistent crystal balance -- replaces LevelProgress.GetLocalCrystal's
        // `Funds.Crystal - PaidForRevive` (which would now double-subtract, since PayReviveFor
        // already reduced Funds.Crystal). Used for the revive-affordability display/check.
        public static int LocalCrystalReal()
        {
            try { return GameTypes.FundsCrystal(GameTypes.GetFunds(GameTypes.GetUserInfo())); }
            catch { return 0; }
        }

        // ===========================================================================
        // Item 3 -- solo raids. The raid teleport chain (RaidTeleportManager
        // RequestAddNewPlayer -> AddNewPlayer -> TeleportPlayersToXxx) is all photonView.RPC
        // to PhotonTargets.All, which only executes locally when PhotonNetwork.offlineMode is
        // true (ExecuteRpc loopback) and needs isMasterClient==true (also offlineMode). In
        // normal-player mode offlineMode is false in the Castle hub, so the whole chain is
        // dropped and the player is stuck on the prep spot. Force offlineMode on before the
        // chain (safe: setter no-ops if already offline, refuses if connected).
        // ===========================================================================
        public static void EnsureRaidOffline()
        {
            try
            {
                var pnT = Reflect.FindType("PhotonNetwork");
                if (pnT == null) { Debug.Log("[OfflinePatch] EnsureRaidOffline: PhotonNetwork type not found"); return; }
                var offProp = pnT.GetProperty("offlineMode", BindingFlags.Static | BindingFlags.Public);
                if (offProp == null) return;
                if ((bool)offProp.GetValue(null, null)) return; // already offline
                var connProp = pnT.GetProperty("connected", BindingFlags.Static | BindingFlags.Public);
                bool connected = connProp != null && (bool)connProp.GetValue(null, null);
                if (connected) { Debug.Log("[OfflinePatch] EnsureRaidOffline: PhotonNetwork.connected -> not switching"); return; }
                offProp.SetValue(null, true, null);
                Debug.Log("[OfflinePatch] EnsureRaidOffline: PhotonNetwork.offlineMode = true (solo raid teleport)");
            }
            catch (Exception ex) { Debug.Log("[OfflinePatch] EnsureRaidOffline error: " + ex); }
        }

        // Item (solo-raid spawner): the raid spawn chain is entirely Photon-gated --
        // DarkTowerSpawner.StartSpawnRPC does `if(isMasterClient) photonView.RPC("BattleInfo",All)`,
        // SpawnWave does `if(isMasterClient) StartSpawnWave`, and StartSpawnWave calls
        // PhotonNetwork.InstantiateSceneObject. ALL of these succeed only when the client is in a
        // room: connectionStateDetailed==Joined (=> inRoom==true) requires offlineMode==true AND
        // offlineModeRoom!=null. If the raid scene has no offline room, InstantiateSceneObject
        // early-returns null ("Client should be in a room") -> no mobs spawn. Also the raid
        // manager Init derefs PhotonNetwork.room.playerCount, so a null room NREs Init outright.
        // Guarantee a local offline room at raid Init: set the offline flag and, if there's no
        // room, replicate EnterOfflineRoom's core (Room + local actor id 1) WITHOUT its
        // SendMonoMessage(OnJoinedRoom/OnConnectedToMaster) calls, so there's no re-entrancy.
        public static void EnsureRaidOfflineRoom()
        {
            try
            {
                var pn = Reflect.FindType("PhotonNetwork");
                if (pn == null) { Debug.Log("[OfflinePatch] EnsureRaidOfflineRoom: PhotonNetwork not found"); return; }
                var offField = pn.GetField("isOfflineMode", BindingFlags.NonPublic | BindingFlags.Static);
                var roomField = pn.GetField("offlineModeRoom", BindingFlags.NonPublic | BindingFlags.Static);
                if (offField == null || roomField == null) { Debug.Log("[OfflinePatch] EnsureRaidOfflineRoom: fields missing"); return; }

                bool isOff = (bool)offField.GetValue(null);
                if (!isOff)
                {
                    // Only switch to offline if not genuinely connected (dead Photon => connected false).
                    var connProp = pn.GetProperty("connected", BindingFlags.Public | BindingFlags.Static);
                    if (connProp != null && (bool)connProp.GetValue(null, null))
                    {
                        Debug.Log("[OfflinePatch] EnsureRaidOfflineRoom: genuinely connected -> skip");
                        return;
                    }
                    offField.SetValue(null, true);
                }

                if (roomField.GetValue(null) != null) return; // already in an offline room

                var roomType = roomField.FieldType; // Room
                var roomOptionsType = Reflect.FindType("RoomOptions");
                object opts = roomOptionsType != null ? Activator.CreateInstance(roomOptionsType) : null;
                ConstructorInfo ctor = null;
                foreach (var c in roomType.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
                {
                    var ps = c.GetParameters();
                    if (ps.Length == 2 && ps[0].ParameterType == typeof(string)) { ctor = c; break; }
                }
                if (ctor == null) { Debug.Log("[OfflinePatch] EnsureRaidOfflineRoom: Room ctor not found"); return; }
                object newRoom = ctor.Invoke(new object[] { "offline_raid", opts });
                roomField.SetValue(null, newRoom);

                var mcf = roomType.GetField("masterClientIdField", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
                if (mcf != null) mcf.SetValue(newRoom, 1);

                var npField = pn.GetField("networkingPeer", BindingFlags.NonPublic | BindingFlags.Static)
                    ?? pn.GetField("networkingPeer", BindingFlags.Public | BindingFlags.Static);
                object np = npField != null ? npField.GetValue(null) : null;
                if (np != null)
                {
                    var chg = np.GetType().GetMethod("ChangeLocalID", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (chg != null) chg.Invoke(np, new object[] { 1 });
                }
                Debug.Log("[OfflinePatch] EnsureRaidOfflineRoom: offline room established (inRoom=true, spawner enabled)");
            }
            catch (Exception ex) { Debug.Log("[OfflinePatch] EnsureRaidOfflineRoom error: " + ex); }
        }

        // A patched Connection.LeaveRoom fires its callback synchronously but must
        // ALSO actually leave the offline room, exactly like PhotonNetwork.LeaveRoom()
        // does offline (offlineModeRoom = null). Without this, PhotonNetwork.room stays
        // the OLD room, so Connection.JoinOrCreateRoom's "room exists, different name"
        // branch calls LeaveRoom(JoinOrCreateRoom) which re-invokes JoinOrCreateRoom
        // with the room UNCHANGED -> unbounded synchronous recursion -> the raid scene
        // never loads (ENTER at the raid teleport appears to do nothing). Clearing the
        // room lets the following JoinOrCreateRoom create the new (raid) room cleanly.
        public static void ClearOfflineRoom()
        {
            try
            {
                var pn = Reflect.FindType("PhotonNetwork");
                if (pn == null) return;
                var roomField = pn.GetField("offlineModeRoom", BindingFlags.NonPublic | BindingFlags.Static);
                if (roomField != null) roomField.SetValue(null, null);
            }
            catch (Exception ex) { Debug.Log("[OfflinePatch] ClearOfflineRoom error: " + ex); }
        }

        // ===========================================================================
        // Items 5&6 -- premium set/bundle popup (PremiumPackage) bought with GEMS not dollars.
        // The client already holds the pack's items (UIPack.gameItems); convert the USD price
        // to a gem cost, deduct gems, grant the items locally, persist. No IAP/server round-trip.
        // ===========================================================================
        public static int PackageGemCostFromPrice(float usdPrice)
        {
            int gems = (int)(usdPrice * 20f + 0.5f); // ~20 gems per USD (Fiery Set $4.99 -> 100 gems)
            return Math.Max(10, gems);
        }

        public static string PackageGemPriceText(object pack)
        {
            try
            {
                float price = Convert.ToSingle(pack.GetType().GetField("price").GetValue(pack));
                return PackageGemCostFromPrice(price).ToString("#,0") + " Gems";
            }
            catch { return ""; }
        }

        public static void BuyPackageWithGems(object pack)
        {
            try
            {
                if (pack == null) return;
                var pt = pack.GetType();
                float price = Convert.ToSingle(pt.GetField("price").GetValue(pack));
                int cost = PackageGemCostFromPrice(price);

                object ui = GameTypes.GetUserInfo();
                object cur = GameTypes.GetFunds(ui);
                int gold = GameTypes.FundsGold(cur), crystal = GameTypes.FundsCrystal(cur), teeth = GameTypes.FundsTeeth(cur);
                if (crystal < cost) { GameAlert("Not enough gems", "You need " + cost + " gems for this package."); return; }

                object nf = GameTypes.NewFunds(gold, crystal - cost, teeth);
                GameTypes.SetFunds(ui, nf);
                GameTypes.PersistFunds(nf);

                object items = pt.GetField("gameItems").GetValue(pack); // List<InvGameItem>
                var accountStateT = Asm.GetType("AccountState");
                var addGen = accountStateT.GetMethod("AddGeneratedItems", BindingFlags.Static | BindingFlags.Public);
                if (addGen != null && items != null) addGen.Invoke(null, new object[] { items });
                GameTypes.SaveAll();

                // mark the promotion consumed so it doesn't linger
                try
                {
                    int id = Convert.ToInt32(pt.GetField("id").GetValue(pack));
                    var pmT = Reflect.FindType("PromotionManager");
                    var rsit = GameTypes.T("Common.Types.ResourcesShopItemType") ?? Reflect.FindType("ResourcesShopItemType");
                    var buyPromo = pmT != null ? pmT.GetMethod("BuyPromotion", BindingFlags.Static | BindingFlags.Public) : null;
                    if (buyPromo != null && rsit != null) buyPromo.Invoke(null, new object[] { Enum.ToObject(rsit, id) });
                }
                catch { }

                GameAlert("Package purchased", "Paid " + cost + " gems. Items added to your inventory.");
                Debug.Log("[OfflinePatch] BuyPackageWithGems: -" + cost + " gems, granted package items");

                try
                {
                    var popupT = Reflect.FindType("PopUpController");
                    var close = popupT != null ? popupT.GetMethod("ClosePopUp", new Type[] { typeof(bool) }) : null;
                    if (close != null) close.Invoke(null, new object[] { true });
                    else { var close0 = popupT != null ? popupT.GetMethod("ClosePopUp", Type.EmptyTypes) : null; if (close0 != null) close0.Invoke(null, null); }
                }
                catch { }
            }
            catch (Exception ex) { Debug.Log("[OfflinePatch] BuyPackageWithGems error: " + ex); }
        }

        // Overwrites the SET popup's price label with the gem cost (last, in SetPackage's tail)
        // so the dollar string never shows. Gifts keep their disabled label untouched.
        public static void SetPackagePriceLabel(object premiumPackage)
        {
            try
            {
                if (premiumPackage == null) return;
                var t = premiumPackage.GetType();
                var packF = t.GetField("currentPack", BindingFlags.NonPublic | BindingFlags.Instance);
                object pack = packF != null ? packF.GetValue(premiumPackage) : null;
                if (pack == null) return;
                bool isGift = false;
                var giftF = pack.GetType().GetField("isGift");
                if (giftF != null) isGift = (bool)giftF.GetValue(pack);
                if (isGift) return; // gift labels are intentionally disabled
                var labelF = t.GetField("priceLabel");
                object priceLabel = labelF != null ? labelF.GetValue(premiumPackage) : null;
                if (priceLabel == null) return;
                var textP = priceLabel.GetType().GetProperty("text");
                if (textP != null) textP.SetValue(priceLabel, PackageGemPriceText(pack), null);
            }
            catch (Exception ex) { Debug.Log("[OfflinePatch] SetPackagePriceLabel error: " + ex); }
        }

        // Build the granted items for a promotion/resource package (server side of the
        // BuyResources op), from ResourcesHelper.GetPromotion(type).ItemIds -- the same source
        // the client uses to build UIPack.gameItems. Also computes the gem cost from the
        // promotion's USD price. Returns an empty list if the type is not a known promotion.
        public static List<Dictionary<byte, object>> PromotionItemDicts(byte ti, out int gemCost)
        {
            gemCost = 0;
            var result = new List<Dictionary<byte, object>>();
            try
            {
                var resHelperT = Reflect.FindType("ResourcesHelper");
                var rsit = GameTypes.T("Common.Types.ResourcesShopItemType") ?? Reflect.FindType("ResourcesShopItemType");
                if (resHelperT == null || rsit == null) return result;
                var getPromoM = resHelperT.GetMethod("GetPromotion", BindingFlags.Static | BindingFlags.Public);
                if (getPromoM == null) return result;
                object promo = getPromoM.Invoke(null, new object[] { Enum.ToObject(rsit, ti) });
                if (promo == null) return result;

                try { float price = Convert.ToSingle(promo.GetType().GetProperty("Price").GetValue(promo, null)); gemCost = PackageGemCostFromPrice(price); } catch { }

                var itemIds = promo.GetType().GetProperty("ItemIds").GetValue(promo, null) as IEnumerable;
                if (itemIds != null)
                {
                    var invGameItemT = Asm.GetType("InvGameItem");
                    var createM = invGameItemT.GetMethod("Create", BindingFlags.Static | BindingFlags.Public);
                    foreach (var bidl in itemIds)
                    {
                        int bid = Convert.ToInt32(bidl.GetType().GetProperty("BaseItemId").GetValue(bidl, null));
                        int lvl = Convert.ToInt32(bidl.GetType().GetProperty("Level").GetValue(bidl, null));
                        object gi = createM.Invoke(null, new object[] { bid, lvl });
                        result.Add(Wire.ItemDict(gi));
                    }
                }
            }
            catch (Exception ex) { Debug.Log("[OfflinePatch] PromotionItemDicts error: " + ex); }
            return result;
        }

        // ===========================================================================
        // Premium heroes (Pandaren=5, Duelist=6, Engineer=7) have no 3D prefab or UI
        // icon/sprite in the offline build -- Resources.Load(<name>) returns null, which
        // NREs Inventory.CreateDoll / NetworkGameManager.InstantiateHero. Map their asset
        // lookups onto a base hero (5->AxeMan, 6->SwordsMan, 7->Archer) so they render and
        // play as base-look-alikes. Base types (0-4) return their own name/index unchanged.
        // ===========================================================================
        private static readonly string[] _prefabNames = { "AxeMan", "SwordsMan", "Archer", "Mage", "Any", "AxeMan", "SwordsMan", "Archer" };

        public static string PrefabPathFor(int t)
        {
            return (t >= 0 && t < _prefabNames.Length) ? _prefabNames[t] : "AxeMan";
        }

        // Remap a HeroType index into the private heroIconNames/heroSpriteNames arrays so
        // premium heroes borrow a base hero's icon/sprite (5->0, 6->1, 7->2).
        public static int BaseHeroIndex(int t)
        {
            return (t >= 5 && t <= 7) ? t - 5 : t;
        }

        // ===========================================================================
        // Quest reward claim (offline). Server-authoritative quests (CompleteQuest op 185,
        // TalkNpc op 175) get an EMPTY item list from the local server, and
        // DeserializeToGameItems turns null into an empty (non-null) list -- so the client's
        // own `obj ?? quest.GetRewardItems()` fallback never fires and nothing is granted.
        // Injected at UIQuestDetails.OnCompleteQuest entry: for a NON-local quest, resolve the
        // client's own computed reward (quest.GetRewardItems()) and credit its currency
        // (gold=-3000/crystal=-4000/teeth=-7000 pseudo-items, which AddGeneratedItems no-ops);
        // the returned list flows into the original body which shows the popup and grants
        // items/potions/exp. Local quests already work (credited via the response side-channel),
        // so they pass through untouched to avoid double-crediting.
        // ===========================================================================
        public static object ResolveQuestReward(object quest, object currentObj)
        {
            try
            {
                if (quest == null) return currentObj;
                var qt = quest.GetType();
                bool isLocal = (bool)qt.GetProperty("IsLocal").GetValue(quest, null);
                if (isLocal) return currentObj; // local quests already fully handled
                object items = qt.GetMethod("GetRewardItems").Invoke(quest, null);
                int gold = 0, crystal = 0, teeth = 0;
                if (items is System.Collections.IEnumerable en)
                {
                    foreach (var it in en)
                    {
                        if (it == null) continue;
                        int bid = Convert.ToInt32(it.GetType().GetProperty("baseItemID").GetValue(it, null));
                        int cnt = Convert.ToInt32(it.GetType().GetProperty("Count").GetValue(it, null));
                        if (bid == -3000) gold += cnt;
                        else if (bid == -4000) crystal += cnt;
                        else if (bid == -7000) teeth += cnt;
                    }
                }
                if (gold != 0 || crystal != 0 || teeth != 0)
                {
                    object ui = GameTypes.GetUserInfo();
                    object cur = GameTypes.GetFunds(ui);
                    object nf = GameTypes.NewFunds(GameTypes.FundsGold(cur) + gold, GameTypes.FundsCrystal(cur) + crystal, GameTypes.FundsTeeth(cur) + teeth);
                    GameTypes.SetFunds(ui, nf);
                    GameTypes.SaveAll();
                    Debug.Log("[OfflinePatch] ResolveQuestReward: credited gold=" + gold + " crystal=" + crystal + " teeth=" + teeth);
                }
                return items;
            }
            catch (Exception ex) { Debug.Log("[OfflinePatch] ResolveQuestReward error: " + ex); return currentObj; }
        }

        // (CreateAllHeroesOffline and GiveStarterGear moved to SaveManager.PremiumHeroes.cs in Phase 5.)

        // ===========================================================================
        // Free +5 health flask + +5 mana flask each time an entire campaign area/zone is
        // cleared (Forest end=lvl6, Desert=14, Swamp=23, Winter=32). Called from the Awake
        // restore hook (runs on home-arrival after a mission); a persistent once-flag per
        // boundary makes each area reward exactly once. UserInfo potions persist natively.
        // Phase 5 (a former hidden core change, now a switch): Flags.AreaClearFlasksKey. Off (absent = the
        // original, which had no such reward) grants nothing and writes no offline_areapot_*
        // marker, so turning it on later still pays every area already cleared. The premium-hero
        // earn route is a SEPARATE injected call (GrantEarnedPremiumHeroes), so it fires on an
        // area clear whatever this switch says. Boundaries: CampaignRules.AreaClearLevels().
        // ===========================================================================
        private static bool _areaFlasksOffLogged;

        public static void GrantAreaClearPotions()
        {
            try
            {
                if (!Flags.On(Flags.AreaClearFlasksKey))
                {
                    if (!_areaFlasksOffLogged) { _areaFlasksOffLogged = true; Debug.Log("[OfflinePatch] GrantAreaClearPotions: switch off (original: no area-clear flasks)"); }
                    return;
                }
                var asm = Asm;
                if (asm == null) return;
                var accountStateT = asm.GetType("AccountState");
                var userInfoT = asm.GetType("UserInfo");
                var keysT = asm.GetType("Keys");
                object ui = accountStateT.GetField("UserInfo", BindingFlags.Static | BindingFlags.Public).GetValue(null);
                if (ui == null) return;
                int finished = ReadFinishedLevel();
                if (finished < 0) return;

                var getIntM = keysT.GetMethod("GetInt", BindingFlags.Static | BindingFlags.Public, null, new Type[] { typeof(string), typeof(int) }, null);
                var setIntM = keysT.GetMethod("SetInt", BindingFlags.Static | BindingFlags.Public, null, new Type[] { typeof(string), typeof(int) }, null);
                var addHeal = accountStateT.GetMethod("AddHealPotion", BindingFlags.Static | BindingFlags.Public);
                var addMana = accountStateT.GetMethod("AddManaPotion", BindingFlags.Static | BindingFlags.Public);
                int[] boundaries = CampaignRules.AreaClearLevels();
                bool granted = false;
                foreach (int b in boundaries)
                {
                    if (finished < b) continue;
                    string flag = "offline_areapot_" + b;
                    if ((int)getIntM.Invoke(null, new object[] { flag, 0 }) == 1) continue;
                    addHeal.Invoke(null, new object[] { 5 });
                    addMana.Invoke(null, new object[] { 5 });
                    setIntM.Invoke(null, new object[] { flag, 1 });
                    granted = true;
                    Debug.Log("[OfflinePatch] GrantAreaClearPotions: area (through lvl " + b + ") cleared -> +5 health +5 mana flask");
                }
                if (granted)
                {
                    PersistPotions(userInfoT, ui, setIntM);
                    try { asm.GetType("CodeStage.AntiCheat.ObscuredTypes.ObscuredPrefs").GetMethod("Save").Invoke(null, null); } catch { }
                }
            }
            catch (Exception ex) { Debug.Log("[OfflinePatch] GrantAreaClearPotions error: " + ex); }
        }

        // ===========================================================================
        // Monetary swap replacing the real-money gem shop: buying a crystal package costs
        // gold (50 gold = 1 gem), buying a gold package costs gems (1 gem = 50 gold), scaled
        // by each package's amount. Pure-local Funds math; no IAP/server round-trip.
        // `shopItem` is the ResourcesShopItem whose Buy button was clicked.
        // Phase 5 (a former hidden core change, now a switch): Flags.ResourceSwapKey (the swap and its gold->gem->
        // gold loop). Off does NOT run the original ButtonClicked body: that is
        // PurchasesTool.BuyProduct, a real-money Steam microtransaction (SteamHelper.StartBuyItem)
        // or a dead server request, which no switch may start. Off = no exchange and no funds
        // change, with one plain alert, i.e. the original shop's offline result (nothing bought).
        // This is the second listed exception to "off = the original" (launcher/DECISIONS.md).
        // ===========================================================================
        public static void SwapResourcesForPackage(object shopItem)
        {
            try
            {
                if (shopItem == null) return;
                var iapF = shopItem.GetType().GetField("iapProduct", BindingFlags.Instance | BindingFlags.NonPublic);
                object iap = (iapF != null) ? iapF.GetValue(shopItem) : null;
                if (iap == null) return; // FreeCrystals / unset -> ignore
                if (!Flags.On(Flags.ResourceSwapKey))
                {
                    GameAlert("Shop unavailable", "Gold and gems cannot be bought here. The gold and gem exchange is switched off for this profile.");
                    Debug.Log("[OfflinePatch] SwapResourcesForPackage: switch off -> no exchange, no purchase started");
                    return;
                }
                int ti = Convert.ToInt32(iap.GetType().GetProperty("ItemType").GetValue(iap, null));
                int pkgGold, pkgCrystal;
                ResolvePkg(ti, out pkgGold, out pkgCrystal);

                object ui = GameTypes.GetUserInfo();
                object cur = GameTypes.GetFunds(ui);
                int gold = GameTypes.FundsGold(cur), crystal = GameTypes.FundsCrystal(cur), teeth = GameTypes.FundsTeeth(cur);

                int newGold, newCrystal; string msg;
                int gemCost, goldCost;
                PackageCost(ti, out gemCost, out goldCost);
                if (pkgCrystal > 0)
                {
                    if (gold < goldCost) { GameAlert("Not enough gold", "You need " + goldCost + " gold to get " + pkgCrystal + " gems."); return; }
                    newGold = gold - goldCost; newCrystal = crystal + pkgCrystal;
                    msg = "Exchanged " + goldCost + " gold for " + pkgCrystal + " gems.";
                }
                else if (pkgGold > 0)
                {
                    if (crystal < gemCost) { GameAlert("Not enough gems", "You need " + gemCost + " gems to get " + pkgGold + " gold."); return; }
                    newCrystal = crystal - gemCost; newGold = gold + pkgGold;
                    msg = "Exchanged " + gemCost + " gems for " + pkgGold + " gold.";
                }
                else return;

                object nf = GameTypes.NewFunds(newGold, newCrystal, teeth);
                GameTypes.SetFunds(ui, nf);
                GameTypes.PersistFunds(nf);
                GameAlert("Exchange complete", msg);
                Debug.Log("[OfflinePatch] SwapResourcesForPackage: " + msg + " -> " + newGold + "g/" + newCrystal + "c");
            }
            catch (Exception ex) { Debug.Log("[OfflinePatch] SwapResourcesForPackage error: " + ex); }
        }

        // Canonical offline package amounts + progressive-discount exchange costs: single source
        // of truth for the granted funds (SwapResourcesForPackage), the "amount you get" label
        // (PackageAmountText) and the "amount you pay" label (PackageCostText). ti =
        // ResourcesShopItemType byte: 1-6 crystal/gem package, 7-12 gold/coin package.
        static readonly int[] OfflineGoldPkg = { 0, 0, 0, 0, 0, 0, 0, 500, 1000, 4000, 8000, 16000, 32000 };
        static readonly int[] OfflineGemPkg = { 0, 10, 25, 60, 150, 400, 1000 };

        // Exchange COST tables (progressive discount: bigger package = cheaper per unit).
        // Coin packages (ti 7-12) are paid in GEMS; user-specified 1000g=20, 4000g=60, 8000g=100,
        // 16000g=160 gems; 500g=10 and 32000g=250 extrapolate the same diminishing curve.
        static readonly int[] CoinPkgGemCost = { 0, 0, 0, 0, 0, 0, 0, 10, 20, 60, 100, 160, 250 };
        // Gem packages (ti 1-6) are paid in GOLD, same "cheaper per gem at higher tiers" curve.
        static readonly int[] GemPkgGoldCost = { 0, 500, 1150, 2500, 5500, 13000, 28000 };

        public static void ResolvePkg(int ti, out int gold, out int crystal)
        {
            gold = 0; crystal = 0;
            try
            {
                var resHelperT = GameTypes.T("ResourcesHelper");
                var enumT = GameTypes.T("Common.Types.ResourcesShopItemType") ?? GameTypes.T("ResourcesShopItemType");
                object boxed = Enum.ToObject(enumT, ti);
                object pkgFunds = resHelperT.GetMethod("GetPackageFunds", BindingFlags.Static | BindingFlags.Public).Invoke(null, new object[] { boxed });
                gold = GameTypes.FundsGold(pkgFunds);
                crystal = GameTypes.FundsCrystal(pkgFunds);
            }
            catch { }
            if (ti >= 7 && ti <= 12) gold = OfflineGoldPkg[ti];                    // deterministic coin amounts
            else if (ti >= 1 && ti <= 6 && crystal == 0) crystal = OfflineGemPkg[ti]; // gem fallback
        }

        // The exchange COST for package `ti`: a coin package (7-12) is paid in gems (goldCost=0);
        // a gem package (1-6) is paid in gold (gemCost=0). Progressive discount per the tables.
        public static void PackageCost(int ti, out int gemCost, out int goldCost)
        {
            gemCost = 0; goldCost = 0;
            if (ti >= 7 && ti <= 12) gemCost = CoinPkgGemCost[ti];
            else if (ti >= 1 && ti <= 6) goldCost = GemPkgGoldCost[ti];
        }

        // Label text: the coin/gem amount the package GRANTS (what you receive; description).
        public static string PackageAmountText(int ti)
        {
            try
            {
                int gold, crystal;
                ResolvePkg(ti, out gold, out crystal);
                if (gold > 0) return gold.ToString("#,0") + " Gold";
                if (crystal > 0) return crystal.ToString("#,0") + " Gems";
            }
            catch { }
            return "";
        }

        // Label text shown INSTEAD of the dollar price: the coins/gems NEEDED to complete the
        // exchange (the cost). Matches SwapResourcesForPackage's own charge exactly.
        public static string PackageCostText(int ti)
        {
            try
            {
                int gemCost, goldCost;
                PackageCost(ti, out gemCost, out goldCost);
                if (gemCost > 0) return gemCost.ToString("#,0") + " Gems";
                if (goldCost > 0) return goldCost.ToString("#,0") + " Gold";
            }
            catch { }
            return "";
        }

        // Phase 5 label filters for the resource shop (the patcher calls them in place of the int-only
        // PackageCostText/PackageAmountText calls, passing the label text the original code built):
        // with the exchange on they show the exchange cost / amount exactly as today; with it off
        // they return the original text unchanged (the original store price and amount strings).
        public static string PriceLabel(string original, int ti)
        {
            try { return Flags.On(Flags.ResourceSwapKey) ? PackageCostText(ti) : original; }
            catch { return original; }
        }

        public static string AmountLabel(string original, int ti)
        {
            try { return Flags.On(Flags.ResourceSwapKey) ? PackageAmountText(ti) : original; }
            catch { return original; }
        }

        // A plain one-button game alert (AlertManager.ShowAlert(title, message)); never throws.
        // True when ShowAlert was found and returned without an exception (it may still be
        // queued or suppressed by AlertManager itself, e.g. while it is locked).
        private static bool GameAlert(string title, string message)
        {
            try
            {
                var alertT = Asm.GetType("AlertManager");
                var m = alertT.GetMethod("ShowAlert", BindingFlags.Static | BindingFlags.Public, null, new Type[] { typeof(string), typeof(string) }, null);
                if (m == null) return false;
                m.Invoke(null, new object[] { title, message });
                return true;
            }
            catch (Exception ex) { Debug.Log("[OfflinePatch] GameAlert '" + title + "' failed: " + (ex.InnerException ?? ex).GetType().Name); return false; }
        }

        // FakeExp = 0 on the hero and its party (the undo of a test AddExp: RollbackExp is a no-op
        // offline). Used by ExpSelfTest and the TestDriver's jit_selftest. Never throws.
        internal static void ResetFakeExpOf(object hero)
        {
            try
            {
                FieldInfo fake = hero.GetType().GetField("FakeExp");
                if (fake != null) fake.SetValue(hero, 0);
                PropertyInfo partyProp = hero.GetType().GetProperty("Party");
                var party = partyProp != null ? partyProp.GetValue(hero, null) as System.Collections.IEnumerable : null;
                if (party != null) foreach (object member in party) if (member != null) member.GetType().GetField("FakeExp").SetValue(member, 0);
            }
            catch { }
        }

        // ===========================================================================
        // Diagnostic: dump every offline hero's persisted `exp`, live `FakeExp`, effective
        // `Exp`, and which hero is leader. Injected at exp-persist (mission finish) and
        // exp-restore (Awake) so ONE playthrough shows whether XP is credited and round-trips.
        // ===========================================================================
        public static void LogHeroExp(string tag)
        {
            try
            {
                var asm = Asm;
                if (asm == null) return;
                var accountStateT = asm.GetType("AccountState");
                var heroDataT = asm.GetType("HeroData");
                var userInfoT = asm.GetType("UserInfo");
                object ui = accountStateT.GetField("UserInfo", BindingFlags.Static | BindingFlags.Public).GetValue(null);
                long leaderHeroId = (long)userInfoT.GetProperty("HeroId").GetValue(ui, null);
                var getHeroView = accountStateT.GetMethod("GetHeroView", BindingFlags.Static | BindingFlags.Public);
                var expProp = heroDataT.GetProperty("Exp");
                var fakeExpFld = heroDataT.GetField("FakeExp", BindingFlags.Instance | BindingFlags.Public);
                var typeProp = heroDataT.GetProperty("Type");
                var levelProp = heroDataT.GetProperty("Level");
                var sb = new System.Text.StringBuilder();
                sb.Append("[OfflinePatch] HeroExp(").Append(tag).Append("): leader=").Append(leaderHeroId);
                // Ids 0-6 (Phase 5). The premium ids 4-6 are listed only when that hero exists
                // (checked on the heroes dict: GetHeroView would return CurrentHero for a missing id).
                for (long hid = 0; hid <= CampaignRules.LastHeroId; hid++)
                {
                    if (hid >= CampaignRules.FirstPremiumHeroId && HeroById(hid) == null) continue;
                    object hero = getHeroView.Invoke(null, new object[] { hid });
                    if (hero == null) { sb.Append(" | h").Append(hid).Append("=null"); continue; }
                    int fake = (int)fakeExpFld.GetValue(hero);
                    int eff = (int)expProp.GetValue(hero, null);
                    sb.Append(" | h").Append(hid).Append("(").Append(typeProp.GetValue(hero, null)).Append(") L=").Append(levelProp.GetValue(hero, null)).Append(" exp=").Append(eff - fake).Append(" fake=").Append(fake).Append(" Exp=").Append(eff);
                }
                Debug.Log(sb.ToString());
            }
            catch (Exception ex) { Debug.Log("[OfflinePatch] LogHeroExp error: " + ex); }
        }

        // Optional full tutorial skip: invoke the game's OWN HomeTutorialScript.Skip(), which sets
        // every HomeTutorial progress flag and syncs to disk. Injected at the start of
        // HomeTeleportArrive.PlayScript(), which runs on home arrival BEFORE the tutorial-spawn
        // gate in TeleportFinished -- so the initially-inactive tutorial object is never activated
        // and the player lands directly in the playable village. Reflection-only, idempotent.
        // Phase 5: the switch Flags.SkipTutorialKey decides when eeh_flags.json carries it
        // (the launcher always writes it, so the profile decides); only when the key is absent does
        // the old marker file `skip_tutorial.flag` in the game root (skip_tutorial.bat) decide.
        // Off means "not force-skipped": a save whose tutorial was skipped once stays skipped.
        // This home-arrival hook also shows any queued "New character unlocked" notice (premium
        // earn route), in the finally block so no early return of the skip decision can swallow it.
        public static void SkipTutorialIfRequested()
        {
            try
            {
                string root = Path.GetDirectoryName(Application.dataPath);   // parent of epic_Data
                string marker = Path.Combine(root ?? Application.dataPath, "skip_tutorial.flag");
                bool? switched = Flags.Get(Flags.SkipTutorialKey);
                bool skipIt = switched.HasValue ? switched.Value : File.Exists(marker);
                if (!skipIt) return;
                string why = switched.HasValue ? "switch on" : "skip_tutorial.flag";

                var asm = Asm;
                if (asm == null) { Debug.Log("[OfflinePatch] SkipTutorial: Assembly-CSharp not found"); return; }
                var tutT = asm.GetType("HomeTutorialScript");
                if (tutT == null) { Debug.Log("[OfflinePatch] SkipTutorial: HomeTutorialScript not found"); return; }
                var skip = tutT.GetMethod("Skip", BindingFlags.Static | BindingFlags.Public);
                if (skip == null) { Debug.Log("[OfflinePatch] SkipTutorial: Skip() not found"); return; }
                skip.Invoke(null, null);
                Debug.Log("[OfflinePatch] SkipTutorial: HomeTutorialScript.Skip() invoked (tutorial skipped, " + why + ")");
            }
            catch (Exception ex)
            {
                Debug.Log("[OfflinePatch] SkipTutorial error: " + ex);
            }
            finally
            {
                ShowPendingHeroNotices();
            }
        }

}
}
