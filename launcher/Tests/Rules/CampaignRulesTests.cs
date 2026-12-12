// FILE: launcher/Tests/Rules/CampaignRulesTests.cs
// WHAT: Tests the helper's campaign table (OfflineHelper/CampaignRules.cs, linked into the tests) behind the premium-hero earn route of Phase 5: which finished level earns which hero (Desert 14 the Monk, Swamp 23 the Duelist, Winter 32 the Engineer, nothing for any other type at any level), the fixed hero ids, the area boundaries, the persisted key names and the item uid counter that never goes down.
// ROLE: Tests
// TALKS TO: OfflineHelper/CampaignRules.cs

using EEHOffline;
using Xunit;

namespace EEH.Tests;

public class CampaignRulesTests
{
    public static TheoryData<int, int, bool> EarnTable()
    {
        var table = new TheoryData<int, int, bool>();
        var unlockLevels = new Dictionary<int, int> { [5] = 14, [6] = 23, [7] = 32 };
        foreach (int type in new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8 })
            foreach (int level in new[] { -1, 0, 6, 13, 14, 15, 22, 23, 31, 32, 33, 99 })
                table.Add(type, level, unlockLevels.TryGetValue(type, out int needed) && level >= needed);
        return table;
    }

    [Theory]
    [MemberData(nameof(EarnTable))]
    public void OnlyTheThreePremiumTypesAreEarnedAndOnlyFromTheirArea(int heroType, int finishedLevel, bool earned)
    {
        Assert.Equal(earned, CampaignRules.EarnedNow(heroType, finishedLevel));
    }

    [Theory]
    [InlineData(3, 3)]
    [InlineData(5, 4)]
    [InlineData(6, 5)]
    [InlineData(7, 6)]
    [InlineData(0, -1)]
    [InlineData(4, -1)]
    [InlineData(8, -1)]
    [InlineData(-1, -1)]
    public void EachUnlockableTypeHasItsFixedHeroId(int heroType, int heroId)
    {
        Assert.Equal(heroId, CampaignRules.FixedHeroId(heroType));
    }

    [Fact]
    public void ThePremiumTypesAreTheMonkTheDuelistAndTheEngineerInUnlockOrder()
    {
        Assert.Equal(new[] { 5, 6, 7 }, CampaignRules.PremiumTypes());
        Assert.Equal(new[] { "Monk", "Duelist", "Engineer" }, CampaignRules.PremiumTypes().Select(CampaignRules.EnglishName));
        Assert.All(CampaignRules.PremiumTypes(), type => Assert.True(CampaignRules.IsPremiumType(type)));
        Assert.False(CampaignRules.IsPremiumType(CampaignRules.MageType));
        Assert.Equal(new[] { 4, 5, 6 }, CampaignRules.PremiumTypes().Select(CampaignRules.FixedHeroId));
        Assert.Equal(CampaignRules.FirstPremiumHeroId, CampaignRules.FixedHeroId(CampaignRules.PandarenType));
        Assert.Equal(CampaignRules.LastHeroId, CampaignRules.FixedHeroId(CampaignRules.EngineerType));
    }

    [Fact]
    public void TheAreaBoundariesAreForestDesertSwampWinter()
    {
        Assert.Equal(new[] { 6, 14, 23, 32 }, CampaignRules.AreaClearLevels());
        Assert.NotSame(CampaignRules.AreaClearLevels(), CampaignRules.AreaClearLevels());
    }

    [Fact]
    public void ThePersistedKeysAreTheOfflineNames()
    {
        Assert.Equal("offline_hero_earned_5", CampaignRules.EarnedKey(5));
        Assert.Equal("offline_hero_exp_4", CampaignRules.ExpKey(4));
    }

    [Theory]
    [InlineData(10, 4, 10)]
    [InlineData(4, 10, 10)]
    [InlineData(7, 7, 7)]
    [InlineData(-1, 0, 0)]
    public void TheItemUidCounterNeverGoesDown(long stored, long loadedMax, long expected)
    {
        Assert.Equal(expected, CampaignRules.RaisedUid(stored, loadedMax));
    }
}
