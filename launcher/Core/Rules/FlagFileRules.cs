// FILE: launcher/Core/Rules/FlagFileRules.cs
// WHAT: Pure decisions about the runtime switches (Phase 5, BUILD_PROMPT 7.7, ISS-005): the shipped catalogue read, a profile's flags as the full ordered map (an empty map is a profile from before Phase 5: every switch on), the exact eeh_flags.json text and bytes, the presets, a mode or one switch applied, whether the game folder's patch can switch at all (the capability guard) and Play's refusal when it cannot.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/FlagCatalogue.cs, launcher/Core/Shapes/PatchState.cs, launcher/Core/Shapes/PatchStatus.cs
// EDIT HERE: the preset and mode names and the sentences are the constants in SETUP; the file format is TextOf (keep it parseable by OfflineHelper/FlagsFile.cs, which the tests link).

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class FlagFileRules
{
    public const string UnlockAllKey = "Patch_HeroType_IsAvailable_UnlockAll";
    public const string SkipTutorialKey = "Patch_HomeTeleportArrive_SkipTutorial";
    public const string CustomPreset = "custom";
    public const string FaithfulPreset = "faithful";
    public const string FaithfulGameplayPreset = "faithful-gameplay";
    public const string ComfortOffPreset = "qol-off";
    public const string FaithfulMode = "faithful";
    public const string CustomMode = "custom";
    private const string NoCatalogueReason = "This launcher ships no switch catalogue (Patcher\\flags.json), so it cannot set the game's switches. Reinstall the launcher.";
    private const string NoCataloguePlayMessage = "This launcher ships no switch catalogue (Patcher\\flags.json), so it cannot write the switch file the game reads; the game would run with whatever switches are left in its folder. Reinstall the launcher. Nothing was changed.";
    private const string NoCatalogueProfileMessage = "This launcher ships no switch catalogue (Patcher\\flags.json), so a new profile's switches cannot be written. Reinstall the launcher. Nothing was changed.";
    private const string RepairReason = "Repair to use the gameplay switches: only an offline patch this launcher made and verified can turn changes off.";
    private const string UnsupportedMessage = "This patch cannot switch gameplay changes off, and the profile {0} has some turned off. Repair the game files first. {1}";
    private const string AsIsMessage = "This patch cannot switch gameplay changes. {0} Nothing was changed.";
    private const string GameplayArgumentsMessage = "Give either \"key\" with \"on\", or \"mode\" (faithful or custom), not both.";
    private const string UnknownSwitchMessage = "\"{0}\" is not a switch of this launcher's catalogue, or not a mode (faithful or custom). Nothing was changed.";
    private const string FlagFileArgumentsMessage = "Give \"profile\" or \"preset\" ({0}), not both; with neither, the active profile is used.";
    private const string UnknownPresetMessage = "\"{0}\" is not a preset; the presets are {1}.";
    private const int MaximumKeys = 256;
    private static readonly UTF8Encoding Utf8WithoutMark = new(false, true);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // Patcher\flags.json {"keys": [...], "gameplay": [...]}; null when missing, malformed, empty, duplicated, holding an empty key or a gameplay key
    // that is not a key (the launcher then switches nothing).
    public static FlagCatalogue? ParseCatalogue(string? text)
    {
        try
        {
            FlagCatalogue? catalogue = text is null ? null : JsonSerializer.Deserialize<FlagCatalogue>(text);
            return catalogue is not null && Consistent(catalogue) ? catalogue : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool Consistent(FlagCatalogue catalogue)
    {
        IReadOnlyList<string>? keys = catalogue.Keys, gameplay = catalogue.Gameplay;
        if (keys is null || gameplay is null || keys.Count == 0 || keys.Count > MaximumKeys || keys.Any(string.IsNullOrWhiteSpace))
        {
            return false;
        }
        return keys.Distinct(StringComparer.Ordinal).Count() == keys.Count && gameplay.All(key => keys.Contains(key, StringComparer.Ordinal));
    }

    public static bool IsGameplay(FlagCatalogue catalogue, string key) => catalogue.Gameplay.Contains(key, StringComparer.Ordinal);

    // Every catalogue key in catalogue order with its value: an empty profile map is a profile from before Phase 5, when every change was built in, so
    // every switch is on (launcher/DECISIONS.md, Phase 5 "an empty flags map"); otherwise a key the map lacks is off (the original game), and keys outside
    // the catalogue are left out. Without a catalogue the profile's own map as stored (nothing can be written then; Play refuses).
    public static IReadOnlyDictionary<string, bool> Effective(IReadOnlyDictionary<string, bool> profileFlags, FlagCatalogue? catalogue)
    {
        if (catalogue is null)
        {
            return profileFlags;
        }
        bool before = profileFlags.Count == 0;
        var map = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (string key in catalogue.Keys)
        {
            map[key] = before || (profileFlags.TryGetValue(key, out bool on) && on);
        }
        return map;
    }

    // One value for every key, in catalogue order.
    public static IReadOnlyDictionary<string, bool> Uniform(FlagCatalogue catalogue, Func<string, bool> valueOf)
    {
        var map = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (string key in catalogue.Keys)
        {
            map[key] = valueOf(key);
        }
        return map;
    }

    // The presets of flag-file (launcher/Core/Shapes/FlagFileArguments.cs); null for an unknown name.
    public static IReadOnlyDictionary<string, bool>? Preset(string name, FlagCatalogue catalogue) => name switch
    {
        CustomPreset => Uniform(catalogue, _ => true),
        FaithfulPreset => Uniform(catalogue, _ => false),
        FaithfulGameplayPreset => Uniform(catalogue, key => !IsGameplay(catalogue, key)),
        ComfortOffPreset => Uniform(catalogue, key => IsGameplay(catalogue, key)),
        _ => null,
    };

    public static IReadOnlyList<string> PresetNames => [CustomPreset, FaithfulPreset, FaithfulGameplayPreset, ComfortOffPreset];

    // A mode applied to the full map: faithful turns every gameplay key off, custom every gameplay key on; comfort keys stay. Null for an unknown mode.
    public static IReadOnlyDictionary<string, bool>? WithMode(IReadOnlyDictionary<string, bool> effective, FlagCatalogue catalogue, string mode)
    {
        bool? gameplayOn = mode switch { FaithfulMode => false, CustomMode => true, _ => null };
        return gameplayOn is bool on ? Uniform(catalogue, key => IsGameplay(catalogue, key) ? on : effective.GetValueOrDefault(key)) : null;
    }

    // One switch set on the full map; null for a key outside the catalogue.
    public static IReadOnlyDictionary<string, bool>? WithSwitch(IReadOnlyDictionary<string, bool> effective, FlagCatalogue catalogue, string key, bool on)
    {
        return catalogue.Keys.Contains(key, StringComparer.Ordinal) ? Uniform(catalogue, each => each == key ? on : effective.GetValueOrDefault(each)) : null;
    }

    // The eeh_flags.json text: one flat object, every catalogue key in catalogue order with true or false, two-space indent, LF line ends, one LF at the end.
    public static string TextOf(IReadOnlyDictionary<string, bool> flags, FlagCatalogue catalogue)
    {
        var text = new StringBuilder("{\n");
        for (int index = 0; index < catalogue.Keys.Count; index++)
        {
            string key = catalogue.Keys[index];
            text.Append("  ").Append(JsonSerializer.Serialize(key)).Append(": ").Append(flags.GetValueOrDefault(key) ? "true" : "false");
            text.Append(index + 1 < catalogue.Keys.Count ? ",\n" : "\n");
        }
        return text.Append("}\n").ToString();
    }

    // The file's bytes: UTF-8 without a byte-order mark (the helper reads strict UTF-8).
    public static byte[] BytesOf(string text) => Utf8WithoutMark.GetBytes(text);

    public static string Sha256Of(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    // The capability guard: null when the switches work, else why not. They work only with the shipped catalogue and a patch this launcher's
    // patcher made and verified (patched_verified by a verify record, which also proves the live helper is the shipped one), with no interrupted operation.
    public static string? SupportProblem(FlagCatalogue? catalogue, PatchStatus status)
    {
        if (catalogue is null)
        {
            return NoCatalogueReason;
        }
        bool recordProved = status.State == PatchState.PatchedVerified && status.VerifiedUtc is not null && status.Interrupted is null;
        return recordProved ? null : RepairReason;
    }

    // Play's refusal (FLAGS_UNSUPPORTED): always without a catalogue, because then no switch file can be written and the game would read whatever file
    // an earlier profile left (or, with none, run every change off); while the guard fails only when the profile has a switch off, because a patch
    // that cannot switch runs every change on, which is what an all-on profile asks for anyway (Play still writes that all-on file: launcher/DECISIONS.md, Phase 5).
    public static (ErrorCode Code, string Message)? PlayRefusal(FlagCatalogue? catalogue, string? supportProblem, IReadOnlyDictionary<string, bool> effective, string profileName)
    {
        if (catalogue is null)
        {
            return (ErrorCode.FlagsUnsupported, NoCataloguePlayMessage);
        }
        return supportProblem is null || effective.Values.All(on => on) ? null : (ErrorCode.FlagsUnsupported, string.Format(UnsupportedMessage, profileName, supportProblem));
    }

    // profile-create's refusal without a catalogue (FLAGS_UNSUPPORTED): a new profile's switches are written in full, every one off, and without the
    // catalogue they cannot be; an empty map would later read as a profile from before Phase 5, every switch on. Null with a catalogue.
    public static (ErrorCode Code, string Message)? NewProfileRefusal(FlagCatalogue? catalogue) => catalogue is null ? (ErrorCode.FlagsUnsupported, NoCatalogueProfileMessage) : null;

    // gameplay-set's refusal while the guard fails: nothing can be switched.
    public static (ErrorCode Code, string Message) SwitchRefusal(string supportProblem) => (ErrorCode.FlagsUnsupported, string.Format(AsIsMessage, supportProblem));

    // gameplay-set's arguments: exactly one of {key with on} or {mode}; the sentence of INVALID_ARGUMENT, or null.
    public static string? GameplayArgumentProblem(string? key, bool? on, string? mode)
    {
        bool oneSwitch = key is not null && on is not null && mode is null;
        bool oneMode = key is null && on is null && mode is not null;
        return oneSwitch || oneMode ? null : GameplayArgumentsMessage;
    }

    // The INVALID_ARGUMENT sentence of a key outside the catalogue or an unknown mode.
    public static string UnknownSwitch(string keyOrMode) => string.Format(UnknownSwitchMessage, keyOrMode);

    // flag-file's arguments: not both a profile and a preset; the sentence of INVALID_ARGUMENT, or null.
    public static string? FlagFileArgumentProblem(string? profileId, string? preset)
    {
        return profileId is not null && preset is not null ? string.Format(FlagFileArgumentsMessage, string.Join(", ", PresetNames)) : null;
    }

    public static string UnknownPreset(string preset) => string.Format(UnknownPresetMessage, preset, string.Join(", ", PresetNames));

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/FlagsActions.cs, launcher/Core/Actions/LaunchOptionsActions.cs, launcher/Core/Actions/PlayActions.cs, launcher/Core/Rules/GameplayRules.cs and the tests)
}
