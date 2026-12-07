// FILE: launcher/Tests/Rules/GameplayRulesTests.cs
// WHAT: Tests the Gameplay rules on the real restoration/data/patch_classes.json (read only, found above the test binaries; skipped when the checkout has none): four gameplay rows all locked on with the concept's titles, four comfort rows (the two raid entries as one), Skip the home tutorial switchable and off by default, the mode Faithful (locked rows are not a choice) and not fully faithful (FaithfulAvailable false); and on small texts: the "_comment" string and broken entries skipped, malformed JSON empty, a profile flag, Faithful when nothing is on.
// ROLE: Tests
// TALKS TO: launcher/Core/Rules/GameplayRules.cs, launcher/Core/Shapes/GameplayEntry.cs, launcher/Core/Shapes/GameplayMode.cs, launcher/Core/Shapes/PatchClassEntry.cs

using EEH.Core.Rules;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public class GameplayRulesTests
{
    private static readonly IReadOnlyDictionary<string, bool> NoFlags = new Dictionary<string, bool>();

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
    public void TheRealFileGivesFourGameplayAndFourComfortRows()
    {
        string? text = RealPatchClasses();
        Assert.SkipUnless(text is not null, "restoration/data/patch_classes.json is not in this checkout");
        IReadOnlyDictionary<string, PatchClassEntry> classes = GameplayRules.Parse(text!);
        IReadOnlyList<GameplayEntry> gameplay = GameplayRules.EntriesOf(classes, GameplayRules.GameplayClass, NoFlags);
        IReadOnlyList<GameplayEntry> comfort = GameplayRules.EntriesOf(classes, GameplayRules.ComfortClass, NoFlags);
        Assert.Equal(4, gameplay.Count);
        Assert.All(gameplay, entry => Assert.True(entry.Locked && entry.On));
        Assert.Equal(
            new[] { "All heroes available", "Companions get 60% experience", "Fallen party members still earn experience", "Three times the experience on replayed missions" },
            gameplay.Select(entry => entry.Title).Order());
        Assert.Equal(4, comfort.Count);
        Assert.Equal(
            new[] { "Faster world map drag with a mouse", "No roll on left double-click", "Raid intro shortened from 10 to 5 seconds", "Skip the home tutorial" },
            comfort.Select(entry => entry.Title).Order());
        GameplayEntry tutorial = comfort.Single(entry => entry.Patch == "Patch_HomeTeleportArrive_SkipTutorial");
        Assert.False(tutorial.Locked);
        Assert.False(tutorial.On);
        // Locked-on rows are built into the patch, not a choice: the mode stays Faithful and FaithfulAvailable (the ISS-005 note) says it is not fully faithful.
        Assert.Equal(GameplayMode.Faithful, GameplayRules.ModeOf(gameplay));
        Assert.False(GameplayRules.FaithfulAvailable(gameplay));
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
    public void ProfileFlagsMergedRowsAndTheMode()
    {
        string text = "{\"X(One)\": {\"class\": \"qol\", \"toggle\": true}, \"X(Two)\": {\"class\": \"qol\", \"toggle\": true}, \"G\": {\"class\": \"gameplay_modification\", \"toggle\": true}}";
        IReadOnlyDictionary<string, PatchClassEntry> classes = GameplayRules.Parse(text);
        IReadOnlyList<GameplayEntry> comfort = GameplayRules.EntriesOf(classes, GameplayRules.ComfortClass, new Dictionary<string, bool> { ["X"] = true });
        Assert.Equal(new GameplayEntry("X", "qol", "X", true, false, null), Assert.Single(comfort));
        IReadOnlyList<GameplayEntry> gameplay = GameplayRules.EntriesOf(classes, GameplayRules.GameplayClass, NoFlags);
        Assert.Equal(GameplayMode.Faithful, GameplayRules.ModeOf(gameplay));
        Assert.True(GameplayRules.FaithfulAvailable(gameplay));
        Assert.Equal(GameplayMode.Custom, GameplayRules.ModeOf(GameplayRules.EntriesOf(classes, GameplayRules.GameplayClass, new Dictionary<string, bool> { ["G"] = true })));
    }
}
