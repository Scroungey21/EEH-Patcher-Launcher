// FILE: launcher/Core/Rules/GameplayRules.cs
// WHAT: Pure decisions of the Gameplay and graphics panel's lists (BUILD_PROMPT 5.5, Phase 5): the Gameplay changes and Comfort rows from the shipped switch catalogue (one row per flag key, in its order, with the concept's titles and patch_classes.json's reason when the install has one), switchable only while the capability guard passes and "Locked on" otherwise; without a catalogue the rows of restoration/data/patch_classes.json (read entry by entry, its "_comment" string skipped, the two raid entries as one row), all locked on; and the mode they add up to.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/FlagCatalogue.cs, launcher/Core/Shapes/GameplayEntry.cs, launcher/Core/Shapes/GameplayMode.cs, launcher/Core/Shapes/PatchClassEntry.cs, launcher/Core/Rules/FlagFileRules.cs
// EDIT HERE: the class names are the constants in SETUP and the titles are TitleOf; a key without a title shows its own name. patch_classes.json's "toggle" gates nothing here (Phase 5): it feeds restoration/tools/manifest.py only.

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

    // The rows of one class. With a catalogue: its keys of that class (gameplay keys for gameplay_modification, the rest for qol) in catalogue order;
    // switchable (the guard passes): On is the profile's effective flag; otherwise Locked and On (the patch runs every change). Without one: Phase 4's
    // patch_classes.json rows, all locked on (nothing can switch).
    public static IReadOnlyList<GameplayEntry> EntriesOf(FlagCatalogue? catalogue, IReadOnlyDictionary<string, PatchClassEntry> classes, string wantedClass,
        IReadOnlyDictionary<string, bool> effective, bool switchable)
    {
        if (catalogue is null)
        {
            return ClassRows(classes, wantedClass);
        }
        bool gameplay = wantedClass == GameplayClass;
        return catalogue.Keys
            .Where(key => FlagFileRules.IsGameplay(catalogue, key) == gameplay)
            .Select(key => new GameplayEntry(key, wantedClass, TitleOf(key), !switchable || effective.GetValueOrDefault(key), !switchable, WhyOf(classes, key)))
            .ToList();
    }

    // patch_classes.json's reason for a flag key: the first entry whose name, without a "(...)" suffix, is the key.
    private static string? WhyOf(IReadOnlyDictionary<string, PatchClassEntry> classes, string key)
    {
        return classes.FirstOrDefault(pair => BaseName(pair.Key) == key).Value?.Why;
    }

    // Without a catalogue: the entries of one class in file order, entries with the same base name ("Patch_RaidIntroDelay_Halve(...)" twice) as one row.
    private static IReadOnlyList<GameplayEntry> ClassRows(IReadOnlyDictionary<string, PatchClassEntry> classes, string wantedClass)
    {
        var rows = new List<GameplayEntry>();
        foreach ((string name, PatchClassEntry entry) in classes.Where(pair => pair.Value.Class == wantedClass))
        {
            string patch = BaseName(name);
            if (rows.All(existing => existing.Patch != patch))
            {
                rows.Add(new GameplayEntry(patch, entry.Class, TitleOf(patch), true, true, entry.Why));
            }
        }
        return rows;
    }

    // The concept's plain title of a switch; a key without one shows its own name.
    private static string TitleOf(string patch)
    {
        return patch switch
        {
            "Patch_FinishLevelHelper_GetPartyExp_Rate" => "Companions get 60% experience",
            "Patch_HeroType_IsAvailable_UnlockAll" => "All heroes available",
            "Patch_FinishLevelHelper_GetFullExp_RepeatBonus" => "Three times the experience on replayed missions",
            "Patch_AccountState_AddExp_DeadGetExp" => "Fallen party members still earn experience",
            "GrantAreaClearPotions" => "Five health and five mana flasks for each cleared area",
            "SwapResourcesForPackage" => "Gold and crystal exchange in the resource shop",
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

    // Custom while any gameplay change is on, a locked-on one included (a patch that cannot switch is not faithful); Faithful when every one is off.
    public static GameplayMode ModeOf(IReadOnlyList<GameplayEntry> gameplay)
    {
        return gameplay.Any(entry => entry.On) ? GameplayMode.Custom : GameplayMode.Faithful;
    }

    // Phase 6, "Faithful means none" (the user, 2026-12-12): an enabled mod of class gameplay_modification also makes the profile Custom
    // (launcher/Core/Rules/ModOrderRules.cs HasGameplayModification gives gameplayModEnabled).
    public static GameplayMode ModeOf(IReadOnlyList<GameplayEntry> gameplay, bool gameplayModEnabled)
    {
        return gameplayModEnabled ? GameplayMode.Custom : ModeOf(gameplay);
    }

    // The mode can be chosen only when no gameplay row is locked on.
    public static bool ModeChoosable(IReadOnlyList<GameplayEntry> gameplay) => !gameplay.Any(entry => entry.Locked);

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/LaunchOptionsActions.cs and launcher/Tests/Rules/GameplayRulesTests.cs)
}
