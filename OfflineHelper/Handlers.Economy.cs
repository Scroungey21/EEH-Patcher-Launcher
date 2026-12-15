using System;
using System.Collections.Generic;

namespace EEHOffline
{
    // Economy ops. Ground truth for "who mutates what" was verified by reading each op's
    // real OnXxxHandler(response) body in the decompiled source (not guessed):
    //
    //   - SellItem: OnSellItemHandler removes the item itself using response.ItemId; it does
    //     NOT touch funds -- gold is credited purely via the ChangePropertiesDTO side-channel
    //     (ChangeGold/ChangeCrystal/ChangeTeeth, the new ABSOLUTE totals), so this handler
    //     computes SellPrice and puts new totals in the response; it never removes the item.
    //   - ExtendItem/UseItem/UpdateInventory/Revive/MagicBox: the client's own response
    //     handler does 100% of the mutation itself (Craft, RemoveItem, HealthPotions--, etc.)
    //     using objects it already has in scope -- an empty, validly-shaped response is all
    //     that's needed to stop the loading alert from hanging forever.
    //   - UpgradeSkill: the client's handler increments the skill itself
    //     (AccountState.UpdateSkillForHero) -- this handler must NOT also increment it (would
    //     double-apply). It only validates + deducts cost via ChangeGold/ChangeCrystal, using
    //     AbilityHelper.GetFunds (the game's own formula) with the hero's CURRENT skill level.
    //   - UnlockHero/ChangeHero: the client's handler calls
    //     AccountState.UpdateReceivedHeroes(response.Heroes, response.Inventory) -- and
    //     CRITICALLY, passing a non-null Inventory list makes it CLEAR AccountState.CommonItems
    //     and replace it wholesale, so ChangeHero must omit Inventory (leave CommonItems
    //     untouched) while UnlockHero must resend the FULL current CommonItems snapshot.
    public static partial class Handlers
    {
        public static HandlerResult SellItem(Dictionary<byte, object> req)
        {
            long uid = Convert.ToInt64(req[Wire.C_ItemId]);
            object item = GameTypes.FindItemByUid(GameTypes.HeroInventory(GameTypes.CurrentHero), uid);
            if (item == null) return HandlerResult.Ok(new Dictionary<byte, object> { [Wire.C_ItemId] = uid });

            object price = GameTypes.ItemSellPrice(item);
            var resp = new Dictionary<byte, object> { [Wire.C_ItemId] = uid };
            CreditIntoResponse(resp, GameTypes.FundsGold(price), GameTypes.FundsCrystal(price), GameTypes.FundsTeeth(price));
            GameTypes.SaveAll();
            return HandlerResult.Ok(resp);
        }

        // Full server-exchange purchase (normal player mode). Inventory.BuyItem now fires the
        // real BuyItemOp round-trip (patcher drops only its ShowLoadingAlert so the synchronous
        // local response can't hang an alert). SaveManager.BuyItemServer validates + deducts +
        // persists funds and returns the bought item (code 175); the client's own
        // OnBuyItemHandler grants it + runs statistics / purchase-quest / achievements. Replaces
        // the ad-hoc SaveManager.BuyOffline path for the merchant (WingsSlot still uses BuyOffline).
        public static HandlerResult BuyItem(Dictionary<byte, object> req)
        {
            int itemId = Convert.ToInt32(req[Wire.C_BaseItemId]); // BuyItemRequest.TypeId (code 184)
            Dictionary<byte, object> resp;
            short rc;
            SaveManager.BuyItemServer(itemId, out resp, out rc);
            return new HandlerResult { ReturnCode = rc, Params = resp };
        }

        public static HandlerResult ExtendItem(Dictionary<byte, object> req)
#if EEH_ANDROID
            => AndroidForge.ExtendItem(req);
#else
            => HandlerResult.Ok();
#endif
        public static HandlerResult UseItem(Dictionary<byte, object> req) => HandlerResult.Ok();
        public static HandlerResult UpdateInventory(Dictionary<byte, object> req) => HandlerResult.Ok();
        public static HandlerResult Revive(Dictionary<byte, object> req) => HandlerResult.Ok();
        // ROOT CAUSE (user-reported "diamonds from lobby chests don't register"): read
        // DiamondController.PickUpLoot() in the decompiled source -- the client ONLY does two
        // things client-side for a magic-box pickup: shows a cosmetic "+1 Crystal" floating
        // text, and increments AccountState.UserInfo.MagicBoxPickedUpCrystals (a DAILY COUNTER
        // used purely for the 12/day cooldown gate, NOT the actual crystal balance). The real
        // currency credit was always meant to arrive from the server via the ChangePropertiesDTO
        // side-channel on the MagicBoxResponse -- which P0's log-only Dispatch, and this
        // session's earlier (incorrect) assumption that "the client already grants it locally",
        // never sent. MagicBoxHelper.GetCount(BaseItemType.Crystals, _) is hardcoded to return 1
        // regardless of its second argument (verified by reading its body) -- reflected here for
        // architectural consistency; the catch below is a verified, not guessed, fallback to
        // that exact same constant if the reflection lookup fails for any reason, so this fix
        // can never silently regress to granting nothing again.
        public static HandlerResult MagicBox(Dictionary<byte, object> req)
        {
            short crystalCount = 1;
            try
            {
                var magicBoxHelperT = GameTypes.T("Common.Helpers.MagicBoxHelper");
                var baseItemTypeT = GameTypes.T("BaseItemType");
                var levelProgressTypeT = GameTypes.T("LevelProgressType");
                object baseItemTypeCrystals = Enum.Parse(baseItemTypeT, "Crystals");

                object userInfo = GameTypes.GetUserInfo();
                object finishedLevelObj = Reflect.Unobscure(Reflect.Prop(GameTypes.UserInfoT, "FinishedLevel").GetValue(userInfo, null));
                object levelProgressType = Enum.ToObject(levelProgressTypeT, Convert.ToInt16(finishedLevelObj));

                crystalCount = (short)Reflect.Method(magicBoxHelperT, "GetCount").Invoke(null, new object[] { baseItemTypeCrystals, levelProgressType });
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.Log("[LocalServer] MagicBox: MagicBoxHelper.GetCount reflection failed, using verified fallback constant (1 crystal): " + ex);
            }

            var resp = new Dictionary<byte, object>();
            if (crystalCount != 0) CreditIntoResponse(resp, 0, crystalCount, 0);
            GameTypes.SaveAll();
            UnityEngine.Debug.Log("[LocalServer] MagicBox: credited " + crystalCount + " crystal(s)");
            return HandlerResult.Ok(resp);
        }

        public static HandlerResult UpgradeSkill(Dictionary<byte, object> req)
        {
            byte skillNumber = Convert.ToByte(req[Wire.C_SkillNumber]);
            object hero = GameTypes.CurrentHero;
            byte currentLevel = GameTypes.GetSkillLevel(hero, skillNumber);
            object abilityTypeBoxed = Enum.ToObject(GameTypes.AbilityTypeT, skillNumber);
            object price = GameTypes.AbilityHelperGetFunds(currentLevel, abilityTypeBoxed);

            object userInfo = GameTypes.GetUserInfo();
            object have = GameTypes.GetFunds(userInfo);
            if (!GameTypes.FundsHas(have, price))
                return new HandlerResult { ReturnCode = 32647, Params = new Dictionary<byte, object>() }; // CustomErrorCode.UpgradeSkillFailed

            var resp = new Dictionary<byte, object>();
            CreditIntoResponse(resp, -GameTypes.FundsGold(price), -GameTypes.FundsCrystal(price), -GameTypes.FundsTeeth(price));
            GameTypes.SaveAll();
            return HandlerResult.Ok(resp);
        }

        // UnlockHero grants a new (premium) hero type. HeroData.CreateNewHero + AccountState.UpdateHero
        // already do the real work (including seeding the new hero's default weapon/armor into
        // AccountState.CommonItems, mirroring the game's own onboarding path for the 4 starter
        // heroes) -- this handler only prices it via HeroHelper.GetHeroPriceUnlock (the game's
        // own formula) and echoes back the resulting state so the client's
        // UpdateReceivedHeroes(...) call is a lossless no-op re-confirmation, not a second
        // mutation.
        public static HandlerResult UnlockHero(Dictionary<byte, object> req)
        {
            byte heroTypeByte = Convert.ToByte(req[Wire.C_HeroType]);
            object heroTypeBoxed = Enum.ToObject(GameTypes.T("Common.Types.HeroType"), heroTypeByte);

            var heroHelperT = GameTypes.T("Common.Helpers.HeroHelper");
            object price = Reflect.Method(heroHelperT, "GetHeroPriceUnlock").Invoke(null, new object[] { heroTypeBoxed });

            object userInfo = GameTypes.GetUserInfo();
            object have = GameTypes.GetFunds(userInfo);
            if (!GameTypes.FundsHas(have, price))
                return new HandlerResult { ReturnCode = 32609, Params = new Dictionary<byte, object>() }; // CustomErrorCode.UnlockHeroFailed

            // Phase 5: the Mage and the premium heroes get their FIXED ids (CampaignRules: Mage 3,
            // Pandaren 4, Duelist 5, Engineer 6), the ids CreateAllHeroesOffline and the exp/party/
            // inventory keys use; max+1 could collide with them. A fixed id already taken means the
            // hero is owned (or the id is held) -> UnlockHeroFailed, nothing charged. Other types
            // keep the old max+1 rule.
            var heroes = GameTypes.HeroesDict();
            long newId = CampaignRules.FixedHeroId(heroTypeByte);
            if (newId >= 0 && SaveManager.HeroById(newId) != null)
                return new HandlerResult { ReturnCode = 32609, Params = new Dictionary<byte, object>() }; // CustomErrorCode.UnlockHeroFailed
            if (newId < 0)
            {
                newId = 0;
                foreach (var k in heroes.Keys) { long id = Convert.ToInt64(k); if (id >= newId) newId = id + 1; }
            }
            long[] partyIds = new long[0];
            object newHero = GameTypes.CreateNewHero((int)newId, heroTypeBoxed, partyIds); // also seeds CommonItems with default gear
            GameTypes.UpdateHero(newHero);
            // A paid unlock of a premium hero counts as earned, so it survives a restart while
            // "All heroes available" is off (CreateAllHeroesOffline recreates earned heroes).
            if (CampaignRules.IsPremiumType(heroTypeByte)) GameTypes.KeysSetInt(CampaignRules.EarnedKey(heroTypeByte), 1);

            var resp = new Dictionary<byte, object>
            {
                [Wire.C_Heroes] = new List<Dictionary<byte, object>> { Wire.HeroDict(newHero) },
                [Wire.C_Inventory] = Wire.ItemDictList(GameTypes.CommonItems()), // full current snapshot -- client REPLACES CommonItems with this
            };
            CreditIntoResponse(resp, -GameTypes.FundsGold(price), -GameTypes.FundsCrystal(price), -GameTypes.FundsTeeth(price));
            GameTypes.SaveAll();
            return HandlerResult.Ok(resp);
        }

        // ChangeHero switches the party leader among ALREADY-owned heroes. AccountState.SetLeader
        // is called by the client itself (not from response data) -- Heroes must be a non-null
        // (but can be empty) list to satisfy the non-optional DataMember; Inventory MUST be
        // omitted (leaving it null) since a non-null value makes the client WIPE
        // AccountState.CommonItems and replace it with exactly what's sent.
        public static HandlerResult ChangeHero(Dictionary<byte, object> req)
        {
            return HandlerResult.Ok(new Dictionary<byte, object>
            {
                [Wire.C_Heroes] = new List<Dictionary<byte, object>>(),
#if EEH_ANDROID
                [Wire.C_Inventory] = Wire.ItemDictList(GameTypes.CommonItems()),
#endif
            });
        }

        // BuyResources: real-money IAP (Steam billing, dead for years). Converted to a local
        // GEM purchase (items 5&6): the package's contents come from the game's own promotion
        // table (ResourcesHelper.GetPromotion(type).ItemIds, via SaveManager.PromotionItemDicts),
        // the gem cost from its price. Deduct gems + return the items so the client's
        // OnBuyResources/OnSuccessBuyResources grants them exactly as against a real server. The
        // premium-set popup (PremiumPackage) is handled directly (SaveManager.BuyPackageWithGems)
        // and never reaches here; this covers the remaining promotion buy surfaces. If the type
        // is not a known promotion, honestly fail (unchanged OnBuyResourcesFail UI).
        public static HandlerResult BuyResources(Dictionary<byte, object> req)
        {
            try
            {
                byte ti = req.TryGetValue((byte)162, out var p) ? Convert.ToByte(p) : (byte)0; // ResourcePackage
                int gemCost;
                var items = SaveManager.PromotionItemDicts(ti, out gemCost);
                if (items == null || items.Count == 0)
                    return new HandlerResult { ReturnCode = 32648, Params = new Dictionary<byte, object>() }; // BuyResourcesFailed
                object userInfo = GameTypes.GetUserInfo();
                if (gemCost > 0 && GameTypes.FundsCrystal(GameTypes.GetFunds(userInfo)) < gemCost)
                    return new HandlerResult { ReturnCode = 32648, Params = new Dictionary<byte, object>() }; // not enough gems
                var resp = new Dictionary<byte, object>();
                if (gemCost > 0) CreditIntoResponse(resp, 0, -gemCost, 0);
                resp[Wire.C_ListOfItem] = items; // code 175
                GameTypes.SaveAll();
                UnityEngine.Debug.Log("[LocalServer] BuyResources: package " + ti + " -> -" + gemCost + " gems, granted " + items.Count + " item(s)");
                return HandlerResult.Ok(resp);
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.Log("[LocalServer] BuyResources error: " + ex);
                return new HandlerResult { ReturnCode = 32648, Params = new Dictionary<byte, object>() };
            }
        }

        public static HandlerResult StartBuyResources(Dictionary<byte, object> req)
            => new HandlerResult { ReturnCode = 32576, Params = new Dictionary<byte, object>() }; // StartBuyResourcesFailed

        // Writes ChangeGold/ChangeCrystal/ChangeTeeth (new ABSOLUTE totals, matching
        // Funds.Set(AmountType,value) semantics) for a +delta (credit) or -delta (deduct)
        // applied to the account's CURRENT funds. Only includes a code when that currency
        // actually changed (matches the DTO's IsOptional=true fields).
        private static void CreditIntoResponse(Dictionary<byte, object> resp, int deltaGold, int deltaCrystal, int deltaTeeth)
        {
            object userInfo = GameTypes.GetUserInfo();
            object have = GameTypes.GetFunds(userInfo);
            int newGold = Math.Max(0, GameTypes.FundsGold(have) + deltaGold);
            int newCrystal = Math.Max(0, GameTypes.FundsCrystal(have) + deltaCrystal);
            int newTeeth = Math.Max(0, GameTypes.FundsTeeth(have) + deltaTeeth);
            if (deltaGold != 0) resp[Wire.C_ChangeGold] = newGold;
            if (deltaCrystal != 0) resp[Wire.C_ChangeCrystal] = newCrystal;
            if (deltaTeeth != 0) resp[Wire.C_ChangeTeeth] = newTeeth;
            // Also mutate live state directly (belt-and-suspenders): PostProcess/ChangePropertiesDTO
            // relies on Operations.TryGetOperation resolving correctly, which is already validated,
            // but funds are load-bearing enough to not depend on a single code path.
            GameTypes.SetFunds(userInfo, GameTypes.NewFunds(newGold, newCrystal, newTeeth));
            GameTypes.PersistFunds(GameTypes.GetFunds(userInfo));
        }
    }
}
