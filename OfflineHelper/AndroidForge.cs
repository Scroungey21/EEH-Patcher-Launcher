#if EEH_ANDROID
using System;
using System.Collections.Generic;
using UnityEngine;

namespace EEHOffline
{
    internal static class AndroidForge
    {
        private const short RequestRejected = 32598;
        private const short RollFailed = 32651;

        internal static HandlerResult ExtendItem(Dictionary<byte, object> request)
        {
            var result = HandlerResult.Ok();
            if (request == null || !request.TryGetValue(Wire.C_ItemId, out object itemValue) || !(itemValue is long itemId)
                || !request.TryGetValue(Wire.C_ExtendItemId, out object gemValue) || !(gemValue is long gemId))
            {
                result.ReturnCode = RequestRejected;
                return result;
            }

            result.AndroidCanDeliver = delegate
            {
                PrepareUpgrade(result, itemId, gemId);
                return true;
            };
            return result;
        }

        private static void PrepareUpgrade(HandlerResult result, long itemId, long gemId)
        {
            var hero = GameTypes.CurrentHero;
            var inventory = hero == null ? null : GameTypes.HeroInventory(hero);
            if (inventory == null)
            {
                result.ReturnCode = RequestRejected;
                return;
            }
            var item = GameTypes.FindItemByUid(inventory, itemId);
            var gem = GameTypes.FindItemByUid(inventory, gemId);
            if (item == null || gem == null || !GameTypes.ItemCraftable(item))
            {
                result.ReturnCode = RequestRejected;
                return;
            }

            Type helper = GameTypes.T("Common.Helpers.CraftHelper");
            var gemType = Enum.ToObject(GameTypes.T("Common.Types.BaseItemType"), GameTypes.ItemBaseId(gem));
            int level = GameTypes.ItemLevelOrCount(item);
            var itemType = Reflect.GetProp(GameTypes.ItemBase(item), GameTypes.InvBaseItemT, "Type");
            if (Reflect.Method(helper, "GetGemParams", 1).Invoke(null, new[] { gemType }) == null
                || !(bool)Reflect.Method(helper, "CanCraft", 3).Invoke(null, new[] { level, gemType, itemType }))
            {
                result.ReturnCode = RequestRejected;
                return;
            }

            var price = Reflect.Method(GameTypes.InvGameItemT, "GetUpgradePrice", 1).Invoke(item, new[] { gem });
            var user = GameTypes.GetUserInfo();
            if (!GameTypes.FundsHas(GameTypes.GetFunds(user), price))
            {
                result.ReturnCode = RequestRejected;
                return;
            }

            // Roll using a boxed copy. The game's response callbacks consume the gem and apply the upgrade.
            bool succeeded = (bool)Reflect.Method(helper, "CraftLevel", 2).Invoke(null, new[] { gemType, level });
            if (!succeeded) result.ReturnCode = RollFailed;
            result.AndroidCommit = delegate
            {
                GameTypes.TryDeduct(user, price);
                AndroidSession.SaveProgress();
                Debug.Log("[EEHAndroid] Forge settled, success=" + succeeded + ", gold cost=" + GameTypes.FundsGold(price));
            };
        }
    }
}
#endif
