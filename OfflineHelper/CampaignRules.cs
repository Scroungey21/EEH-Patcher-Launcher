#if NETCOREAPP
#nullable disable
#endif

namespace EEHOffline
{
    // ===========================================================================
    // CampaignRules: pure campaign-area facts shared by the area-clear flask reward and the
    // premium-hero earn route (Phase 5, the user's decision of 2026-12-07), so both read ONE boundary table.
    //
    // PURE: no UnityEngine, no IO, no reflection, no static state (methods return fresh arrays),
    // C# 7.3. The launcher's tests compile this same file (a linked Compile item in
    // launcher/Tests/EEH.Tests.csproj) and check its tables, so keep it free of anything
    // net35-only or Unity-only.
    //
    //   Area clears (UserInfo.FinishedLevel >= boundary, the comparison GrantAreaClearPotions has
    //   always used): Forest 6, Desert 14, Swamp 23, Winter 32.
    //   Earn route, only while the "All heroes available" switch is off:
    //     Desert cleared (14) -> Monk     (HeroType.Pandaren = 5, fixed hero id 4)
    //     Swamp cleared  (23) -> Duelist  (HeroType.Duelist  = 6, fixed hero id 5)
    //     Winter cleared (32) -> Engineer (HeroType.Engineer = 7, fixed hero id 6)
    //   Fixed hero ids (CreateAllHeroesOffline has always used them; UnlockHero now uses them
    //   instead of max+1): Mage 3 -> 3, Pandaren 5 -> 4, Duelist 6 -> 5, Engineer 7 -> 6.
    //   Persisted keys (the game's obfuscated Keys store, like every other offline_* key):
    //     offline_hero_earned_<heroType> = 1   (heroType as its number, e.g. offline_hero_earned_5)
    //     offline_hero_exp_<heroId>            (the key SendResult has always used for ids 0-3)
    // ===========================================================================
    public static class CampaignRules
    {
        public const int MageType = 3;
        public const int PandarenType = 5;
        public const int DuelistType = 6;
        public const int EngineerType = 7;

        public const int ForestClearLevel = 6;
        public const int DesertClearLevel = 14;
        public const int SwampClearLevel = 23;
        public const int WinterClearLevel = 32;

        public const int FirstPremiumHeroId = 4;
        public const int LastHeroId = 6;

        // The four area-clear boundaries in campaign order.
        public static int[] AreaClearLevels()
        {
            return new[] { ForestClearLevel, DesertClearLevel, SwampClearLevel, WinterClearLevel };
        }

        // The three premium hero types in unlock order.
        public static int[] PremiumTypes()
        {
            return new[] { PandarenType, DuelistType, EngineerType };
        }

        // The finished level that earns a premium hero type, or -1 for any other type.
        public static int UnlockLevelFor(int heroType)
        {
            switch (heroType)
            {
                case PandarenType: return DesertClearLevel;
                case DuelistType: return SwampClearLevel;
                case EngineerType: return WinterClearLevel;
                default: return -1;
            }
        }

        // True when finishedLevel has cleared the area that earns heroType (premium types only).
        public static bool EarnedNow(int heroType, int finishedLevel)
        {
            int level = UnlockLevelFor(heroType);
            return level > 0 && finishedLevel >= level;
        }

        // The fixed hero id of an unlockable type, or -1 (base types 0-2 are created by Awake itself).
        public static int FixedHeroId(int heroType)
        {
            switch (heroType)
            {
                case MageType: return 3;
                case PandarenType: return 4;
                case DuelistType: return 5;
                case EngineerType: return 6;
                default: return -1;
            }
        }

        public static bool IsPremiumType(int heroType)
        {
            return heroType == PandarenType || heroType == DuelistType || heroType == EngineerType;
        }

        // English fallback for the alert when the game's own Language lookup fails.
        public static string EnglishName(int heroType)
        {
            switch (heroType)
            {
                case MageType: return "Wizard";
                case PandarenType: return "Monk";
                case DuelistType: return "Duelist";
                case EngineerType: return "Engineer";
                default: return "hero " + heroType;
            }
        }

        public static string EarnedKey(int heroType)
        {
            return "offline_hero_earned_" + heroType;
        }

        public static string ExpKey(long heroId)
        {
            return "offline_hero_exp_" + heroId;
        }

        // The item uid counter to persist: never lower than what is already stored, because the
        // stored items of an absent premium hero (offline_inv_hero_4..6) still hold their uids.
        public static long RaisedUid(long stored, long loadedMax)
        {
            return stored > loadedMax ? stored : loadedMax;
        }
    }
}
