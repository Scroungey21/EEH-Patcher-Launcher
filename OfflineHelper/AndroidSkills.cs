#if EEH_ANDROID
using System;
using System.Collections.Generic;
using UnityEngine;

namespace EEHOffline
{
    internal static class AndroidSkills
    {
        private const int SkillCount = 3;
        private const int MaxSkillLevel = 11;
        private const short UpgradeFailed = 32647;

        internal static void Restore(object hero)
        {
            for (int skill = 0; skill < SkillCount; skill++)
            {
                int current = GameTypes.GetSkillLevel(hero, skill);
                int saved = GameTypes.KeysGetInt(SkillKey(hero, skill), current);
                if (saved > MaxSkillLevel) continue;
                for (int level = current; level < saved; level++)
                    GameTypes.UpgradeSkillOnHero(hero, skill);
            }
        }

        internal static HandlerResult Upgrade(Dictionary<byte, object> request)
        {
            object value;
            var hero = GameTypes.CurrentHero;
            if (hero == null || request == null || !request.TryGetValue(Wire.C_SkillNumber, out value)
                || !(value is byte) || (byte)value >= SkillCount)
                return new HandlerResult { ReturnCode = UpgradeFailed };

            int skill = (byte)value;
            byte current = GameTypes.GetSkillLevel(hero, skill);
            if (current >= MaxSkillLevel) return new HandlerResult { ReturnCode = UpgradeFailed };

            var ability = Enum.ToObject(GameTypes.AbilityTypeT, skill);
            var price = GameTypes.AbilityHelperGetFunds(current, ability);
            var user = GameTypes.GetUserInfo();
            var key = SkillKey(hero, skill);
            var result = HandlerResult.Ok(new Dictionary<byte, object>());
            object balance = null;

            result.AndroidCanDeliver = delegate
            {
                var funds = GameTypes.GetFunds(user);
                if (!ReferenceEquals(hero, GameTypes.CurrentHero) || GameTypes.GetSkillLevel(hero, skill) != current
                    || GameTypes.KeysGetInt(key, current) > current || !GameTypes.FundsHas(funds, price))
                {
                    result.ReturnCode = UpgradeFailed;
                    result.AndroidCommit = null;
                    return true;
                }

                int gold = GameTypes.FundsGold(price), crystal = GameTypes.FundsCrystal(price), teeth = GameTypes.FundsTeeth(price);
                int remainingGold = GameTypes.FundsGold(funds) - gold;
                int remainingCrystal = GameTypes.FundsCrystal(funds) - crystal;
                int remainingTeeth = GameTypes.FundsTeeth(funds) - teeth;
                balance = GameTypes.NewFunds(remainingGold, remainingCrystal, remainingTeeth);
                if (gold != 0) result.Params[Wire.C_ChangeGold] = remainingGold;
                if (crystal != 0) result.Params[Wire.C_ChangeCrystal] = remainingCrystal;
                if (teeth != 0) result.Params[Wire.C_ChangeTeeth] = remainingTeeth;
                return true;
            };

            result.AndroidCommit = delegate
            {
                // The stock response updates the live skill, sometimes after a quest callback.
                // Save the purchased level alongside the wallet in the same preferences flush.
                GameTypes.SetFunds(user, balance);
                GameTypes.KeysSetInt(key, current + 1);
                GameTypes.PersistFunds(balance);
                Debug.Log("[EEHAndroid] Skill upgrade saved, hero=" + GameTypes.HeroId(hero)
                    + ", skill=" + skill + ", level=" + (current + 1));
            };
            return result;
        }

        private static string SkillKey(object hero, int skill)
        {
            return "offline_hero_skill_" + GameTypes.HeroId(hero) + "_" + skill;
        }
    }
}
#endif
