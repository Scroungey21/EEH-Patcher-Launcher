// FILE: launcher/Tests/Rules/FlagFileRulesTests.cs
// WHAT: Tests the runtime-switch rules (Phase 5): the catalogue read (the shipped Patcher\flags.json is the ten keys, six gameplay; broken ones are refused), the full map of a profile (an empty map is every switch on, a missing key is off, foreign keys are left out), the four presets, a mode and one switch applied, the exact eeh_flags.json text and its bytes (UTF-8 without a mark, LF, one LF at the end), the helper's own reader (OfflineHelper/FlagsFile.cs, linked into the tests) reading every preset back to the same map, the capability guard's matrix, Play's FLAGS_UNSUPPORTED only for a profile with a switch off (and always without the catalogue, as profile-create's), and the argument checks of gameplay-set and flag-file.
// ROLE: Tests
// TALKS TO: launcher/Core/Rules/FlagFileRules.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/FlagCatalogue.cs, launcher/Core/Shapes/PatchJournal.cs, launcher/Core/Shapes/PatchOperation.cs, launcher/Core/Shapes/PatchState.cs, launcher/Core/Shapes/PatchStatus.cs, launcher/Core/Connections/IlPatcherConnection.cs, launcher/Tests/Rules/GameplayRulesTests.cs

using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;
using EEHOffline;
using Xunit;

namespace EEH.Tests;

public class FlagFileRulesTests
{
    private static readonly FlagCatalogue Catalogue = GameplayRulesTests.PhaseFiveCatalogue;
    private static readonly IReadOnlyDictionary<string, bool> NoFlags = new Dictionary<string, bool>();
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);

    private static PatchStatus Status(PatchState state, DateTimeOffset? verifiedUtc = null, PatchJournal? interrupted = null) =>
        new(state, "r", null, null, null, null, null, null, verifiedUtc, interrupted);

    [Fact]
    public void TheShippedCatalogueIsTheTenKeysSixOfThemGameplay()
    {
        FlagCatalogue? shipped = FlagFileRules.ParseCatalogue(IlPatcherConnection.ReadCatalogueText());
        Assert.NotNull(shipped);
        Assert.Equal(Catalogue.Keys, shipped.Keys);
        Assert.Equal(Catalogue.Gameplay, shipped.Gameplay);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("{ not json")]
    [InlineData("{\"keys\": [], \"gameplay\": []}")]
    [InlineData("{\"keys\": [\"A\", \"A\"], \"gameplay\": []}")]
    [InlineData("{\"keys\": [\"A\", \"\"], \"gameplay\": []}")]
    [InlineData("{\"keys\": [\"A\"], \"gameplay\": [\"B\"]}")]
    [InlineData("{\"keys\": [\"A\"]}")]
    public void ABrokenCatalogueIsNone(string? text)
    {
        Assert.Null(FlagFileRules.ParseCatalogue(text));
    }

    [Fact]
    public void AnEmptyMapIsEveryCatalogueSwitchOnAndAMissingKeyIsOff()
    {
        Assert.All(FlagFileRules.Effective(NoFlags, Catalogue).Values, Assert.True);
        IReadOnlyDictionary<string, bool> partial = FlagFileRules.Effective(new Dictionary<string, bool> { [FlagFileRules.UnlockAllKey] = true, ["Foreign"] = true }, Catalogue);
        Assert.Equal(Catalogue.Keys, partial.Keys);
        Assert.Equal([FlagFileRules.UnlockAllKey], partial.Where(pair => pair.Value).Select(pair => pair.Key));
    }

    [Fact]
    public void ThePresetsModesAndOneSwitch()
    {
        Assert.All(FlagFileRules.Preset(FlagFileRules.CustomPreset, Catalogue)!.Values, Assert.True);
        Assert.All(FlagFileRules.Preset(FlagFileRules.FaithfulPreset, Catalogue)!.Values, Assert.False);
        IReadOnlyDictionary<string, bool> faithfulGameplay = FlagFileRules.Preset(FlagFileRules.FaithfulGameplayPreset, Catalogue)!;
        Assert.All(Catalogue.Keys, key => Assert.Equal(!Catalogue.Gameplay.Contains(key), faithfulGameplay[key]));
        IReadOnlyDictionary<string, bool> comfortOff = FlagFileRules.Preset(FlagFileRules.ComfortOffPreset, Catalogue)!;
        Assert.All(Catalogue.Keys, key => Assert.Equal(Catalogue.Gameplay.Contains(key), comfortOff[key]));
        Assert.Null(FlagFileRules.Preset("everything", Catalogue));
        Assert.Equal(["custom", "faithful", "faithful-gameplay", "qol-off"], FlagFileRules.PresetNames);

        IReadOnlyDictionary<string, bool> custom = FlagFileRules.Preset(FlagFileRules.CustomPreset, Catalogue)!;
        Assert.Equal(faithfulGameplay, FlagFileRules.WithMode(custom, Catalogue, FlagFileRules.FaithfulMode));
        Assert.Equal(custom, FlagFileRules.WithMode(faithfulGameplay, Catalogue, FlagFileRules.CustomMode));
        IReadOnlyDictionary<string, bool> allOff = FlagFileRules.Preset(FlagFileRules.FaithfulPreset, Catalogue)!;
        Assert.All(FlagFileRules.WithMode(allOff, Catalogue, FlagFileRules.CustomMode)!, pair => Assert.Equal(Catalogue.Gameplay.Contains(pair.Key), pair.Value));
        Assert.Null(FlagFileRules.WithMode(custom, Catalogue, "sometimes"));
        IReadOnlyDictionary<string, bool> one = FlagFileRules.WithSwitch(allOff, Catalogue, "Patch_HeroControl_NoLeftRoll", true)!;
        Assert.Equal(["Patch_HeroControl_NoLeftRoll"], one.Where(pair => pair.Value).Select(pair => pair.Key));
        Assert.Null(FlagFileRules.WithSwitch(allOff, Catalogue, "Foreign", true));
    }

    [Fact]
    public void TheFileTextIsExactAndItsBytesHaveNoMark()
    {
        var small = new FlagCatalogue(["B", "A\"q"], ["B"]);
        string text = FlagFileRules.TextOf(new Dictionary<string, bool> { ["B"] = true }, small);
        Assert.Equal("{\n  \"B\": true,\n  \"A\\u0022q\": false\n}\n", text);
        byte[] bytes = FlagFileRules.BytesOf(text);
        Assert.Equal((byte)'{', bytes[0]);
        Assert.Equal((byte)'\n', bytes[^1]);
        Assert.Equal(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)), FlagFileRules.Sha256Of(bytes));
        string faithful = FlagFileRules.TextOf(FlagFileRules.Preset(FlagFileRules.FaithfulPreset, Catalogue)!, Catalogue);
        Assert.StartsWith("{\n  \"Patch_FinishLevelHelper_GetPartyExp_Rate\": false,\n  \"Patch_HeroType_IsAvailable_UnlockAll\": false,", faithful);
        Assert.EndsWith("  \"Patch_RaidIntroDelay_Halve\": false\n}\n", faithful);
        Assert.Equal(12, faithful.Count(character => character == '\n'));
    }

    // Parity: the helper's strict reader reads every preset's bytes back to the same map, with nothing left out or malformed.
    [Fact]
    public void TheHelpersReaderReadsEveryPresetBack()
    {
        foreach (string name in FlagFileRules.PresetNames)
        {
            IReadOnlyDictionary<string, bool> flags = FlagFileRules.Preset(name, Catalogue)!;
            string decoded = System.Text.Encoding.UTF8.GetString(FlagFileRules.BytesOf(FlagFileRules.TextOf(flags, Catalogue)));
            FlagsFile read = FlagsFile.Parse(decoded);
            Assert.True(read.Ok, read.Error);
            Assert.Empty(read.NonBool);
            Assert.Equal(flags.OrderBy(pair => pair.Key, StringComparer.Ordinal), read.Values.OrderBy(pair => pair.Key, StringComparer.Ordinal));
        }
    }

    [Fact]
    public void TheSwitchesWorkOnlyOnARecordProvedPatchWithTheCatalogue()
    {
        var journal = new PatchJournal(PatchOperation.Repair, "C:\\g", null, "patching", Now, 1, []);
        Assert.Null(FlagFileRules.SupportProblem(Catalogue, Status(PatchState.PatchedVerified, Now)));
        Assert.Contains("Patcher\\flags.json", FlagFileRules.SupportProblem(null, Status(PatchState.PatchedVerified, Now)));
        Assert.StartsWith("Repair to use the gameplay switches", FlagFileRules.SupportProblem(Catalogue, Status(PatchState.PatchedVerified)));
        Assert.NotNull(FlagFileRules.SupportProblem(Catalogue, Status(PatchState.PatchedVerified, Now, journal)));
        foreach (PatchState state in new[] { PatchState.PatchedOutdated, PatchState.Original, PatchState.Modified, PatchState.NotFound })
        {
            Assert.NotNull(FlagFileRules.SupportProblem(Catalogue, Status(state, Now)));
        }
    }

    [Fact]
    public void PlayRefusesOnlyAProfileWithASwitchOffWhileThePatchCannotSwitch()
    {
        IReadOnlyDictionary<string, bool> allOn = FlagFileRules.Preset(FlagFileRules.CustomPreset, Catalogue)!;
        IReadOnlyDictionary<string, bool> oneOff = FlagFileRules.WithSwitch(allOn, Catalogue, "Patch_HeroControl_NoLeftRoll", false)!;
        Assert.Null(FlagFileRules.PlayRefusal(Catalogue, null, oneOff, "Faithful"));
        Assert.Null(FlagFileRules.PlayRefusal(Catalogue, "why", allOn, "Main"));
        var refused = FlagFileRules.PlayRefusal(Catalogue, "why", oneOff, "Faithful");
        Assert.Equal(ErrorCode.FlagsUnsupported, refused!.Value.Code);
        Assert.Contains("Faithful", refused.Value.Message);
        Assert.Contains("why", refused.Value.Message);
        Assert.Equal(ErrorCode.FlagsUnsupported, FlagFileRules.SwitchRefusal("why").Code);
    }

    // Without the catalogue no switch file can be written: Play refuses every profile (an all-on Main included: the game would read whatever file an
    // earlier profile left, or run every change off with none), profile-create refuses, and the stored map is shown as it is.
    [Fact]
    public void WithoutTheCataloguePlayAndProfileCreateRefuse()
    {
        IReadOnlyDictionary<string, bool> allOn = FlagFileRules.Preset(FlagFileRules.CustomPreset, Catalogue)!;
        var refused = FlagFileRules.PlayRefusal(null, null, allOn, "Main");
        Assert.Equal(ErrorCode.FlagsUnsupported, refused!.Value.Code);
        Assert.Contains("Patcher\\flags.json", refused.Value.Message);
        Assert.Equal(ErrorCode.FlagsUnsupported, FlagFileRules.PlayRefusal(null, "why", NoFlags, "Main")!.Value.Code);
        Assert.Equal(ErrorCode.FlagsUnsupported, FlagFileRules.NewProfileRefusal(null)!.Value.Code);
        Assert.Null(FlagFileRules.NewProfileRefusal(Catalogue));
        Assert.Same(allOn, FlagFileRules.Effective(allOn, null));
    }

    [Fact]
    public void TheArgumentChecks()
    {
        Assert.Null(FlagFileRules.GameplayArgumentProblem("K", true, null));
        Assert.Null(FlagFileRules.GameplayArgumentProblem(null, null, "faithful"));
        Assert.NotNull(FlagFileRules.GameplayArgumentProblem(null, null, null));
        Assert.NotNull(FlagFileRules.GameplayArgumentProblem("K", null, null));
        Assert.NotNull(FlagFileRules.GameplayArgumentProblem("K", true, "custom"));
        Assert.NotNull(FlagFileRules.GameplayArgumentProblem(null, true, null));
        Assert.Null(FlagFileRules.FlagFileArgumentProblem(null, null));
        Assert.Null(FlagFileRules.FlagFileArgumentProblem("profile-20261208-120000", null));
        Assert.NotNull(FlagFileRules.FlagFileArgumentProblem("profile-20261208-120000", "faithful"));
        Assert.Contains("qol-off", FlagFileRules.UnknownPreset("x"));
    }
}
