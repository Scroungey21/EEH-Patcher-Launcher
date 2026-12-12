// FILE: launcher/Tests/Rules/GameplayRulesTests.cs
// WHAT: Tests the Gameplay rules. On the real restoration/data/patch_classes.json (read only, found above the test binaries; skipped when the checkout has none): without a catalogue six gameplay rows and four comfort rows, all locked on (nothing can switch), mode Custom, Faithful not available; with the Phase 5 catalogue six gameplay rows and four comfort rows in catalogue order, switchable rows following the profile's flags with patch_classes.json's reasons, locked-on rows when the patch cannot switch. On small texts: the "_comment" string and broken entries skipped, malformed JSON empty, merged raid rows, the mode Faithful only when every gameplay row is off.
// ROLE: Tests
// TALKS TO: launcher/Core/Rules/GameplayRules.cs, launcher/Core/Rules/FlagFileRules.cs, launcher/Core/Shapes/FlagCatalogue.cs, launcher/Core/Shapes/GameplayEntry.cs, launcher/Core/Shapes/GameplayMode.cs, launcher/Core/Shapes/PatchClassEntry.cs

using EEH.Core.Rules;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public class GameplayRulesTests
{
    private static readonly IReadOnlyDictionary<string, bool> NoFlags = new Dictionary<string, bool>();

    // The ten keys of the Phase 5 catalogue (patcher Flags), six of them gameplay, in the patcher's order.
    internal static readonly FlagCatalogue PhaseFiveCatalogue = new(
        ["Patch_FinishLevelHelper_GetPartyExp_Rate", "Patch_HeroType_IsAvailable_UnlockAll", "Patch_FinishLevelHelper_GetFullExp_RepeatBonus",
         "Patch_AccountState_AddExp_DeadGetExp", "GrantAreaClearPotions", "SwapResourcesForPackage", "Patch_HomeTeleportArrive_SkipTutorial",
         "Patch_HeroControl_NoLeftRoll", "Patch_FollowFinger_MapDragSpeed", "Patch_RaidIntroDelay_Halve"],
        ["Patch_FinishLevelHelper_GetPartyExp_Rate", "Patch_HeroType_IsAvailable_UnlockAll", "Patch_FinishLevelHelper_GetFullExp_RepeatBonus",
         "Patch_AccountState_AddExp_DeadGetExp", "GrantAreaClearPotions", "SwapResourcesForPackage"]);

    // restoration/data/patch_classes.json above the test binaries, or null.
    private static string? RealPatchClasses()
    {
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            string candidate = Path.Combine(folder.FullName, "restoration", "data", "patch_classes.json");
            if (File.Exists(candidate))
            {
                return File.ReadAllText(candidate);
            }
        }
        return null;
    }

    [Fact]
    public void WithoutACatalogueTheRealFileGivesLockedOnRows()
    {
        string? text = RealPatchClasses();
        Assert.SkipUnless(text is not null, "restoration/data/patch_classes.json is not in this checkout");
        IReadOnlyDictionary<string, PatchClassEntry> classes = GameplayRules.Parse(text!);
        IReadOnlyList<GameplayEntry> gameplay = GameplayRules.EntriesOf(null, classes, GameplayRules.GameplayClass, NoFlags, true);
        IReadOnlyList<GameplayEntry> comfort = GameplayRules.EntriesOf(null, classes, GameplayRules.ComfortClass, NoFlags, true);
        Assert.Equal(6, gameplay.Count);
        Assert.All(gameplay.Concat(comfort), entry => Assert.True(entry.Locked && entry.On));
        Assert.Equal(
            new[] { "All heroes available", "Companions get 60% experience", "Fallen party members still earn experience", "Five health and five mana flasks for each cleared area",
                "Gold and crystal exchange in the resource shop", "Three times the experience on replayed missions" },
            gameplay.Select(entry => entry.Title).Order());
        Assert.Equal(4, comfort.Count);
        Assert.Equal(
            new[] { "Faster world map drag with a mouse", "No roll on left double-click", "Raid intro shortened from 10 to 5 seconds", "Skip the home tutorial" },
            comfort.Select(entry => entry.Title).Order());
        // A patch that cannot switch runs every change: Custom, and Faithful cannot be chosen.
        Assert.Equal(GameplayMode.Custom, GameplayRules.ModeOf(gameplay));
        Assert.False(GameplayRules.ModeChoosable(gameplay));
    }

    [Fact]
    public void WithTheCatalogueTheRowsAreSwitchesWithTheirReasons()
    {
        string? text = RealPatchClasses();
        Assert.SkipUnless(text is not null, "restoration/data/patch_classes.json is not in this checkout");
        IReadOnlyDictionary<string, PatchClassEntry> classes = GameplayRules.Parse(text!);
        IReadOnlyDictionary<string, bool> flags = FlagFileRules.WithSwitch(FlagFileRules.Preset(FlagFileRules.FaithfulPreset, PhaseFiveCatalogue)!, PhaseFiveCatalogue, FlagFileRules.UnlockAllKey, true)!;
        IReadOnlyList<GameplayEntry> gameplay = GameplayRules.EntriesOf(PhaseFiveCatalogue, classes, GameplayRules.GameplayClass, flags, true);
        IReadOnlyList<GameplayEntry> comfort = GameplayRules.EntriesOf(PhaseFiveCatalogue, classes, GameplayRules.ComfortClass, flags, true);
        Assert.Equal(PhaseFiveCatalogue.Gameplay, gameplay.Select(entry => entry.Patch));
        Assert.Equal(PhaseFiveCatalogue.Keys.Skip(6), comfort.Select(entry => entry.Patch));
        Assert.All(gameplay.Concat(comfort), entry => Assert.False(entry.Locked));
        Assert.Equal([FlagFileRules.UnlockAllKey], gameplay.Where(entry => entry.On).Select(entry => entry.Patch));
        Assert.Equal("Five health and five mana flasks for each cleared area", gameplay.Single(entry => entry.Patch == "GrantAreaClearPotions").Title);
        Assert.NotNull(gameplay.Single(entry => entry.Patch == "Patch_HeroType_IsAvailable_UnlockAll").Why);
        Assert.NotNull(comfort.Single(entry => entry.Patch == "Patch_RaidIntroDelay_Halve").Why);
        Assert.Equal(GameplayMode.Custom, GameplayRules.ModeOf(gameplay));
        Assert.True(GameplayRules.ModeChoosable(gameplay));
        IReadOnlyList<GameplayEntry> faithful = GameplayRules.EntriesOf(PhaseFiveCatalogue, classes, GameplayRules.GameplayClass, FlagFileRules.Preset(FlagFileRules.FaithfulPreset, PhaseFiveCatalogue)!, true);
        Assert.Equal(GameplayMode.Faithful, GameplayRules.ModeOf(faithful));
    }

    [Fact]
    public void WhenThePatchCannotSwitchEveryCatalogueRowIsLockedOn()
    {
        IReadOnlyList<GameplayEntry> gameplay = GameplayRules.EntriesOf(PhaseFiveCatalogue, new Dictionary<string, PatchClassEntry>(), GameplayRules.GameplayClass,
            FlagFileRules.Preset(FlagFileRules.FaithfulPreset, PhaseFiveCatalogue)!, false);
        Assert.Equal(6, gameplay.Count);
        Assert.All(gameplay, entry => Assert.True(entry.Locked && entry.On));
        Assert.Equal(GameplayMode.Custom, GameplayRules.ModeOf(gameplay));
        Assert.False(GameplayRules.ModeChoosable(gameplay));
    }

    [Fact]
    public void CommentsBrokenEntriesAndMalformedJson()
    {
        string text = "{\"_comment\": \"a note\", \"A\": {\"class\": \"qol\", \"toggle\": true, \"why\": \"w\", \"extra\": 1}, \"B\": {\"toggle\": \"yes\", \"class\": \"qol\"}, \"C\": {\"why\": \"no class\"}, \"D\": 5}";
        IReadOnlyDictionary<string, PatchClassEntry> classes = GameplayRules.Parse(text);
        Assert.Equal(["A"], classes.Keys);
        Assert.Equal(new PatchClassEntry("qol", "w", true), classes["A"]);
        Assert.Empty(GameplayRules.Parse("{ not json"));
        Assert.Empty(GameplayRules.Parse("[1, 2]"));
    }

    [Fact]
    public void MergedRowsWithoutACatalogueAndTheModeWithOne()
    {
        string text = "{\"X(One)\": {\"class\": \"qol\", \"toggle\": true}, \"X(Two)\": {\"class\": \"qol\", \"toggle\": true}, \"G\": {\"class\": \"gameplay_modification\", \"toggle\": true}}";
        IReadOnlyDictionary<string, PatchClassEntry> classes = GameplayRules.Parse(text);
        Assert.Equal(new GameplayEntry("X", "qol", "X", true, true, null), Assert.Single(GameplayRules.EntriesOf(null, classes, GameplayRules.ComfortClass, NoFlags, true)));
        var catalogue = new FlagCatalogue(["G", "X"], ["G"]);
        IReadOnlyList<GameplayEntry> off = GameplayRules.EntriesOf(catalogue, classes, GameplayRules.GameplayClass, new Dictionary<string, bool> { ["G"] = false }, true);
        Assert.Equal(GameplayMode.Faithful, GameplayRules.ModeOf(off));
        Assert.True(GameplayRules.ModeChoosable(off));
        IReadOnlyList<GameplayEntry> on = GameplayRules.EntriesOf(catalogue, classes, GameplayRules.GameplayClass, new Dictionary<string, bool> { ["G"] = true }, true);
        Assert.Equal(GameplayMode.Custom, GameplayRules.ModeOf(on));
        Assert.Equal(new GameplayEntry("X", "qol", "X", false, false, null), Assert.Single(GameplayRules.EntriesOf(catalogue, classes, GameplayRules.ComfortClass, NoFlags, true)));
    }
}
