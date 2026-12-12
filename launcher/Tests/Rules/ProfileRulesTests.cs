// FILE: launcher/Tests/Rules/ProfileRulesTests.cs
// WHAT: Tests the profile rules: new ids and their "-n" suffix, which texts are ids (never a path), the name check (empty, too long, control characters, taken, renaming in another case), the default, duplicate and restored names, a new profile's defaults, the Phase 5 switch maps of new, adopted and migrated profiles and the once-only Faithful seed, which profile is active, and the delete and switch refusals in their order.
// ROLE: Tests
// TALKS TO: launcher/Core/Rules/ProfileRules.cs, launcher/Core/Shapes/ActiveProfileRecord.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/Profile.cs, launcher/Core/Shapes/ProfileDisplay.cs, launcher/Core/Shapes/FlagCatalogue.cs, launcher/Tests/Rules/GameplayRulesTests.cs

using EEH.Core.Rules;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public class ProfileRulesTests
{
    private static readonly DateTime Now = new(2026, 12, 6, 21, 30, 5);
    private static readonly DateTimeOffset Early = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static Profile Make(string id, string name, int day) => ProfileRules.NewProfile(id, name, Early.AddDays(day));

    [Fact]
    public void ANewIdIsTheLocalTimeWithAFreeNumber()
    {
        Assert.Equal("profile-20261206-213005", ProfileRules.NewId([], Now));
        Assert.Equal("profile-20261206-213005-2", ProfileRules.NewId(["profile-20261206-213005"], Now));
        Assert.Equal("profile-20261206-213005-3", ProfileRules.NewId(["PROFILE-20261206-213005", "profile-20261206-213005-2"], Now));
    }

    [Theory]
    [InlineData("profile-20261206-213005", true)]
    [InlineData("profile-20261206-213005-12", true)]
    [InlineData("profile-20261206-213005-0", false)]
    [InlineData("profile-20261206-21300", false)]
    [InlineData(@"..\profile-20261206-213005", false)]
    [InlineData("profile-20261206-213005/..", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void OnlyTheIdFormIsAnId(string? text, bool expected)
    {
        Assert.Equal(expected, ProfileRules.IsId(text));
    }

    [Theory]
    [InlineData("   ", ErrorCode.ProfileNameInvalid)]
    [InlineData(null, ErrorCode.ProfileNameInvalid)]
    [InlineData("a\tb", ErrorCode.ProfileNameInvalid)]
    [InlineData("12345678901234567890123456789012345678901", ErrorCode.ProfileNameInvalid)]
    [InlineData("main", ErrorCode.ProfileNameTaken)]
    [InlineData("a\u200Db", ErrorCode.ProfileNameInvalid)]
    [InlineData("\u202Eevil", ErrorCode.ProfileNameInvalid)]
    [InlineData("a\uFEFF", ErrorCode.ProfileNameInvalid)]
    public void BadNamesAreRefused(string? name, ErrorCode expected)
    {
        (string? accepted, ErrorCode? code, string? message) = ProfileRules.CheckName(name, [("profile-20260101-000000", "Main")], null);
        Assert.Null(accepted);
        Assert.Equal(expected, code);
        Assert.Contains("Nothing was changed", message);
    }

    [Fact]
    public void ANameIsTrimmedAndAProfileMayKeepItsOwnNameInAnotherCase()
    {
        Assert.Equal("Second", ProfileRules.CheckName("  Second ", [("profile-20260101-000000", "Main")], null).Name);
        Assert.Equal("MAIN", ProfileRules.CheckName("MAIN", [("profile-20260101-000000", "Main")], "profile-20260101-000000").Name);
        Assert.Equal(40, ProfileRules.CheckName(new string('x', 40), [], null).Name!.Length);
        Assert.Equal("Héros 😀", ProfileRules.CheckName("Héros 😀", [], null).Name);
        Assert.Equal(ErrorCode.ProfileNameInvalid, ProfileRules.CheckName("a\uD83Db", [], null).Code);
        Assert.Equal(ErrorCode.ProfileNameInvalid, ProfileRules.CheckName("a\uDE00b", [], null).Code);
        Assert.Equal(ErrorCode.ProfileNameInvalid, ProfileRules.CheckName("ab\uD83D", [], null).Code);
    }

    [Fact]
    public void DefaultDuplicateAndRestoredNamesAreFree()
    {
        Assert.Equal("Profile 2", ProfileRules.DefaultName(["Main"]));
        Assert.Equal("Profile 4", ProfileRules.DefaultName(["Main", "profile 3", "Profile 3"]));
        Assert.Equal("Main (2)", ProfileRules.DuplicateName("Main", ["Main"]));
        Assert.Equal("Main (3)", ProfileRules.DuplicateName("Main", ["Main", "main (2)"]));
        Assert.Equal("Old", ProfileRules.RestoredName("Old", ["Main"]));
        Assert.Equal("Main (restored)", ProfileRules.RestoredName("Main", ["Main"]));
        Assert.Equal("Main (restored 2)", ProfileRules.RestoredName("Main", ["Main", "Main (restored)"]));
    }

    [Fact]
    public void LongNamesAreShortenedToFortyCharacters()
    {
        string name = new('n', 40);
        string duplicate = ProfileRules.DuplicateName(name, [name]);
        Assert.Equal(40, duplicate.Length);
        Assert.EndsWith(" (2)", duplicate);
        Assert.True(ProfileRules.RestoredName(name, [name]).Length <= 40);
    }

    [Fact]
    public void ShorteningNeverSplitsACharacter()
    {
        string emoji = new string('n', 35) + "😀😀";
        string duplicate = ProfileRules.DuplicateName(emoji, [emoji]);
        Assert.Equal(new string('n', 35) + " (2)", duplicate);
        string accented = new string('n', 34) + "e\u0301e\u0301";
        Assert.Equal(new string('n', 34) + "e\u0301 (2)", ProfileRules.DuplicateName(accented, [accented]));
        Assert.Null(ProfileRules.CheckName(ProfileRules.DuplicateName(emoji, [emoji]), [], null).Code);
    }

    [Fact]
    public void ARestoredProfileKeepsItsIdOnlyWhenItIsFreeAndMatchesItsFolder()
    {
        Profile kept = Make("profile-20260101-000000", "Old", 0);
        Assert.Equal(kept.Id, ProfileRules.RestoredId(kept, kept.Id, ["profile-20260102-000000"], "profile-new"));
        Assert.Equal("profile-new", ProfileRules.RestoredId(kept, kept.Id, ["PROFILE-20260101-000000"], "profile-new"));
        Assert.Equal("profile-new", ProfileRules.RestoredId(kept, "profile-20260103-000000", [], "profile-new"));
    }

    [Fact]
    public void ANewProfileHasTheDefaults()
    {
        Profile profile = ProfileRules.NewProfile("profile-20261206-213005", "Main", Early);
        Assert.Empty(profile.Mods);
        Assert.Empty(profile.Flags);
        Assert.Equal(new ProfileDisplay(1920, 1080, false), profile.Display);
        Assert.True(profile.Reshade);
    }

    // Phase 5: a new profile has every catalogue switch written off, the adopted Main every one on, a profile from before Phase 5 is
    // migrated to every switch on (once: a written map is left alone), and the Faithful seed is decided once, only with an active profile.
    [Fact]
    public void PhaseFiveFlagsOfNewAdoptedAndMigratedProfiles()
    {
        FlagCatalogue catalogue = GameplayRulesTests.PhaseFiveCatalogue;
        Profile created = ProfileRules.NewProfile("profile-20261206-213005", "Profile 2", Early, catalogue);
        Assert.Equal(catalogue.Keys, created.Flags.Keys);
        Assert.All(created.Flags.Values, Assert.False);
        Profile main = ProfileRules.AdoptedProfile("profile-20261206-213005", Early, catalogue);
        Assert.Equal((ProfileRules.AdoptedName, 10), (main.Name, main.Flags.Count));
        Assert.All(main.Flags.Values, Assert.True);
        Assert.Empty(ProfileRules.AdoptedProfile("profile-20261206-213005", Early, null).Flags);
        Profile old = ProfileRules.NewProfile("profile-20261206-213005", "Old", Early);
        Profile migrated = ProfileRules.Migrated(old, catalogue)!;
        Assert.All(migrated.Flags.Values, Assert.True);
        Assert.Equal(catalogue.Keys, migrated.Flags.Keys);
        Assert.Null(ProfileRules.Migrated(created, catalogue));
        Assert.Null(ProfileRules.Migrated(old, null));
    }

    [Fact]
    public void TheFaithfulSeedIsDecidedOnceAfterAdoption()
    {
        Profile main = Make("profile-20260101-000000", "Main", 0);
        Assert.Equal((false, false), ProfileRules.FaithfulSeed(false, [], null));
        Assert.Equal((false, false), ProfileRules.FaithfulSeed(false, [main], null));
        Assert.Equal((false, false), ProfileRules.FaithfulSeed(false, [main], "profile-20990101-000000"));
        Assert.Equal((true, true), ProfileRules.FaithfulSeed(false, [main], main.Id));
        Assert.Equal((false, false), ProfileRules.FaithfulSeed(true, [main], main.Id));
        Profile named = Make("profile-20260102-000000", "faithFUL", 1);
        Assert.Equal((true, false), ProfileRules.FaithfulSeed(false, [main, named], main.Id));
    }

    [Fact]
    public void TheActiveProfileIsActiveJsonsOrTheOldestWithoutASlot()
    {
        Profile first = Make("profile-20260101-000000", "Main", 0);
        Profile second = Make("profile-20260102-000000", "Second", 1);
        Profile[] both = [second, first];
        HashSet<string> all = [first.Id, second.Id];
        Assert.Equal(second.Id, ProfileRules.ActiveOf(new ActiveProfileRecord(second.Id, Early), both, all));
        Assert.Equal(first.Id, ProfileRules.ActiveOf(null, both, new HashSet<string>()));
        Assert.Equal(second.Id, ProfileRules.ActiveOf(new ActiveProfileRecord("profile-20990101-000000", Early), both, new HashSet<string> { first.Id }));
        Assert.Equal(first.Id, ProfileRules.ActiveOf(null, both, all));
        Assert.Null(ProfileRules.ActiveOf(null, [], new HashSet<string>()));
        Assert.Equal([first, second], ProfileRules.OldestFirst(both));
    }

    [Fact]
    public void DeleteRefusesTheActiveThenTheLast()
    {
        Profile main = Make("profile-20260101-000000", "Main", 0);
        Profile other = Make("profile-20260102-000000", "Other", 1);
        Assert.Equal(ErrorCode.ProfileActive, ProfileRules.DeleteRefusal(main, main.Id, 1)!.Value.Code);
        Assert.Equal(ErrorCode.ProfileLast, ProfileRules.DeleteRefusal(other, main.Id, 1)!.Value.Code);
        Assert.Null(ProfileRules.DeleteRefusal(other, main.Id, 2));
    }

    [Fact]
    public void SwitchRefusesTheActiveProfile()
    {
        Profile main = Make("profile-20260101-000000", "Main", 0);
        Assert.Equal(ErrorCode.ProfileActive, ProfileRules.SwitchRefusal(main, main.Id)!.Value.Code);
        Assert.Null(ProfileRules.SwitchRefusal(main, "profile-20260102-000000"));
    }
}
