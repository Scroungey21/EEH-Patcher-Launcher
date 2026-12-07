// FILE: launcher/Core/Rules/GameplayRules.cs
// WHAT: Pure decisions of the Gameplay and graphics panel's lists (BUILD_PROMPT 5.5): restoration/data/patch_classes.json read entry by entry (its "_comment" string skipped), the Gameplay changes and Comfort rows of one class with the concept's titles (the two raid entries as one row), locked on while a patch has no runtime toggle (ISS-005), and the mode they add up to.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/GameplayEntry.cs, launcher/Core/Shapes/GameplayMode.cs, launcher/Core/Shapes/PatchClassEntry.cs
// EDIT HERE: the class names are the constants in SETUP and the titles are TitleOf; a patch without a title shows its own name.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class GameplayRules
{
    public const string GameplayClass = "gameplay_modification";
    public const string ComfortClass = "qol";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // patch name -> entry, in file order, objects only (the "_comment" string and anything without a "class" are skipped). Malformed JSON gives an empty
    // map; the caller logs it.
    public static IReadOnlyDictionary<string, PatchClassEntry> Parse(string patchClassesJson)
    {
        var entries = new Dictionary<string, PatchClassEntry>(StringComparer.Ordinal);
        try
        {
            using JsonDocument document = JsonDocument.Parse(patchClassesJson);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return entries;
            }
            foreach (JsonProperty property in document.RootElement.EnumerateObject())
            {
                if (EntryOf(property.Value) is { } entry)
                {
                    entries[property.Name] = entry;
                }
            }
        }
        catch (JsonException)
        {
            entries.Clear();
        }
        return entries;
    }

    // One entry, or null for a value that is not an object with a class (the "_comment" string) or does not fit the record.
    private static PatchClassEntry? EntryOf(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Object)
        {
            return null;
        }
        try
        {
            PatchClassEntry? entry = value.Deserialize<PatchClassEntry>();
            return entry is { Class.Length: > 0 } ? entry : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // The rows of one class in file order: Locked while the patch has no runtime toggle (shown "Locked on"), On the profile's flag for a switchable one
    // (off when the profile has none). Entries with the same title ("Patch_RaidIntroDelay_Halve(...)" twice) become one row.
    public static IReadOnlyList<GameplayEntry> EntriesOf(IReadOnlyDictionary<string, PatchClassEntry> classes, string wantedClass, IReadOnlyDictionary<string, bool> profileFlags)
    {
        var rows = new List<GameplayEntry>();
        foreach ((string name, PatchClassEntry entry) in classes.Where(pair => pair.Value.Class == wantedClass))
        {
            string patch = BaseName(name);
            bool locked = entry.Toggle != true;
            bool on = locked || (profileFlags.TryGetValue(patch, out bool flag) && flag);
            var row = new GameplayEntry(patch, entry.Class, TitleOf(patch), on, locked, entry.Why);
            int same = rows.FindIndex(existing => existing.Patch == patch);
            if (same < 0)
            {
                rows.Add(row);
            }
            else
            {
                rows[same] = rows[same] with { Locked = rows[same].Locked || locked, On = rows[same].On || on };
            }
        }
        return rows;
    }

    // The concept's plain title of a patch; a patch without one shows its own name.
    private static string TitleOf(string patch)
    {
        return patch switch
        {
            "Patch_FinishLevelHelper_GetPartyExp_Rate" => "Companions get 60% experience",
            "Patch_HeroType_IsAvailable_UnlockAll" => "All heroes available",
            "Patch_FinishLevelHelper_GetFullExp_RepeatBonus" => "Three times the experience on replayed missions",
            "Patch_AccountState_AddExp_DeadGetExp" => "Fallen party members still earn experience",
            "Patch_HomeTeleportArrive_SkipTutorial" => "Skip the home tutorial",
            "Patch_RaidIntroDelay_Halve" => "Raid intro shortened from 10 to 5 seconds",
            "Patch_HeroControl_NoLeftRoll" => "No roll on left double-click",
            "Patch_FollowFinger_MapDragSpeed" => "Faster world map drag with a mouse",
            _ => patch,
        };
    }

    // "Patch_RaidIntroDelay_Halve(BossRaidGameManager)" -> "Patch_RaidIntroDelay_Halve"; other names stay as they are.
    private static string BaseName(string name)
    {
        int open = name.IndexOf('(');
        return open > 0 ? name[..open] : name;
    }

    // Faithful unless the profile switched on a gameplay change it may choose; a locked row is built into the patch, not a choice (ISS-005), so it does not make the mode Custom.
    public static GameplayMode ModeOf(IReadOnlyList<GameplayEntry> gameplay)
    {
        return gameplay.Any(entry => entry.On && !entry.Locked) ? GameplayMode.Custom : GameplayMode.Faithful;
    }

    // Faithful is fully faithful only when no gameplay row is locked on; false shows the ISS-005 note beside the Faithful mode.
    public static bool FaithfulAvailable(IReadOnlyList<GameplayEntry> gameplay) => !gameplay.Any(entry => entry.Locked);

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/LaunchOptionsActions.cs and launcher/Tests/Rules/GameplayRulesTests.cs)
}
