// FILE: launcher/Core/Rules/ModManifestRules.cs
// WHAT: The strict check of eeh-mod.json (BUILD_PROMPT 7.2): at most 256 KiB of UTF-8, one JSON object walked by hand so that every problem is collected, unknown and duplicate keys refused by name, each key's rule, il-patch refused as a code mod; plus the extra rules for repository mods.
// ROLE: Rules
// TALKS TO: launcher/Core/Rules/AndroidModRules.cs, launcher/Core/Rules/ModFileRules.cs, launcher/Core/Rules/ModPathRules.cs, launcher/Core/Rules/ModRules.cs, launcher/Core/Rules/SemanticVersionRules.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/ModClass.cs, launcher/Core/Shapes/ModFile.cs, launcher/Core/Shapes/ModKind.cs, launcher/Core/Shapes/ModManifest.cs, launcher/Core/Shapes/ModPlatform.cs, launcher/Core/Shapes/ModProblem.cs, launcher/Core/Shapes/ModValidation.cs
// EDIT HERE: the keys, limits and sentences are in SETUP; the files, depends and conflicts lists are checked in launcher/Core/Rules/ModFileRules.cs.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class ModManifestRules
{
    public const int MaximumBytes = 256 * 1024;
    public const int MaximumNameLength = 64;
    public const int MaximumIdLength = 64;
    public const string CodeModsSentence = "Code mods are not supported yet.";
    private static readonly IReadOnlyList<string> Keys = ["id", "name", "version", "game", "platforms", "kind", "class", "files", "depends", "conflicts"];
    private static readonly IReadOnlyList<string> RequiredKeys = ["id", "name", "version", "game", "platforms", "kind", "class", "files"];
    private static readonly Regex IdPattern = new(@"^[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?(?:\.[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?)+\z");
    private static readonly UTF8Encoding StrictText = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
    private static readonly JsonDocumentOptions DocumentOptions = new() { MaxDepth = 16 };
    private const string TooBigMessage = "eeh-mod.json is larger than 256 KiB.";
    private const string NotTextMessage = "eeh-mod.json is not UTF-8 text.";
    private const string NotJsonMessage = "eeh-mod.json is not valid JSON ({0}).";
    private const string NotObjectMessage = "eeh-mod.json is not one JSON object.";
    private const string UnknownKeyMessage = "{0} has the key \"{1}\", which the launcher does not know.";
    private const string DuplicateKeyMessage = "{0} has the key \"{1}\" twice.";
    private const string MissingKeyMessage = "{0} has no \"{1}\".";
    private const string NotStringMessage = "\"{0}\" in eeh-mod.json must be a text.";
    private const string IdMessage = "The id \"{0}\" is not reverse-DNS: lower-case letters, digits and dashes in at least two dot-separated parts, at most 64 characters.";
    private const string DeviceIdMessage = "The id \"{0}\" starts with a Windows device name.";
    private const string ReservedIdMessage = "The id \"{0}\" is a name the launcher's mods folder keeps for itself.";
    private const string NameMessage = "The name must be 1 to 64 characters, with no control characters.";
    private const string VersionMessage = "The version \"{0}\" {1}.";
    private const string GameMessage = "The game range \"{0}\" {1}.";
    private const string PlatformsMessage = "\"platforms\" must list windows, android or both, each once.";
    private const string KindMessage = "The kind \"{0}\" is not one of textures, assets, reshade-preset, config, il-patch.";
    private const string CodeModMessage = CodeModsSentence + " This mod is an il-patch mod, which changes the game's code.";
    private const string ClassMessage = "The class \"{0}\" is not one of optional_enhancement, qol, gameplay_modification.";
    private const string NoHashMessage = "{0} has no sha256 in eeh-mod.json; a mod from a repository needs one for every file.";
    private const string IdentityMessage = "The ZIP holds {0} {1}, but the repository lists {2} {3}.";
    private const string Document = "eeh-mod.json";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // Every problem of the file, in the order found, and the manifest when there is none. Problems are MOD_INVALID except il-patch (MOD_UNSUPPORTED).
    public static ModValidation Check(byte[] bytes)
    {
        var problems = new List<ModProblem>();
        string? text = bytes.Length > MaximumBytes ? Fail(problems, TooBigMessage) : TextOf(bytes, problems);
        using JsonDocument? document = text is null ? null : DocumentOf(text, problems);
        if (document is null)
        {
            return new ModValidation(null, problems);
        }
        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            return new ModValidation(null, [Invalid(NotObjectMessage)]);
        }
        ModManifest? manifest = ManifestOf(document.RootElement, problems);
        // A code mod's refusal comes first, so an install answers MOD_UNSUPPORTED with "Code mods are not supported yet." whatever else is wrong.
        var ordered = problems.OrderBy(problem => problem.Code == ErrorCode.ModUnsupported ? 0 : 1).ToList();
        return new ModValidation(ordered.Count == 0 ? manifest : null, ordered);
    }

    private static string? TextOf(byte[] bytes, List<ModProblem> problems)
    {
        try
        {
            int skip = ByteOrderMarkLength(bytes);
            return StrictText.GetString(bytes, skip, bytes.Length - skip);
        }
        catch (DecoderFallbackException)
        {
            return Fail(problems, NotTextMessage);
        }
    }

    private static JsonDocument? DocumentOf(string text, List<ModProblem> problems)
    {
        try
        {
            return JsonDocument.Parse(text, DocumentOptions);
        }
        catch (JsonException exception)
        {
            problems.Add(Invalid(string.Format(CultureInfo.InvariantCulture, NotJsonMessage, exception.Message)));
            return null;
        }
    }

    // The keys first (unknown, twice, missing), then each value; the record only when every value read.
    private static ModManifest? ManifestOf(JsonElement root, List<ModProblem> problems)
    {
        KeyProblems(root, Document, Keys, RequiredKeys, problems);
        string? id = IdOf(StringOf(root, "id", problems), problems);
        string? name = NameOf(StringOf(root, "name", problems), problems);
        string? version = VersionOf(StringOf(root, "version", problems), problems);
        string? game = GameOf(StringOf(root, "game", problems), problems);
        IReadOnlyList<ModPlatform>? platforms = root.TryGetProperty("platforms", out JsonElement listed) ? Collect(PlatformsOf(listed), problems) : null;
        ModKind? kind = KindOf(StringOf(root, "kind", problems), problems);
        ModClass? modClass = ClassOf(StringOf(root, "class", problems), problems);
        IReadOnlyList<ModFile>? files = root.TryGetProperty("files", out JsonElement written) ? ModFileRules.FilesOf(written, kind, problems) : null;
        if (platforms is not null && files is not null && AndroidModRules.PayloadProblem(platforms, files) is string payloadProblem)
        {
            Fail(problems, payloadProblem);
        }
        IReadOnlyDictionary<string, string> depends = ModFileRules.DependsOf(root, id, problems);
        IReadOnlyList<string> conflicts = ModFileRules.ConflictsOf(root, id, problems);
        bool complete = id is not null && name is not null && version is not null && game is not null && platforms is not null && kind is not null
            && modClass is not null && files is not null;
        return complete ? new ModManifest(id!, name!, version!, game!, platforms!, kind!.Value, modClass!.Value, files!, depends, conflicts) : null;
    }

    // Unknown keys and keys written twice, by name, then the required keys that are missing. where names the object ("eeh-mod.json", "files[3]").
    public static void KeyProblems(JsonElement element, string where, IReadOnlyList<string> known, IReadOnlyList<string> required, List<ModProblem> problems)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty property in element.EnumerateObject())
        {
            string? problem = !known.Contains(property.Name) ? UnknownKeyMessage : !seen.Add(property.Name) ? DuplicateKeyMessage : null;
            if (problem is not null)
            {
                problems.Add(Invalid(string.Format(CultureInfo.InvariantCulture, problem, where, property.Name)));
            }
        }
        foreach (string key in required.Where(key => !seen.Contains(key)))
        {
            problems.Add(Invalid(string.Format(CultureInfo.InvariantCulture, MissingKeyMessage, where, key)));
        }
    }

    // A required text value; a present value of another type is a problem, a missing one was already reported by KeyProblems.
    private static string? StringOf(JsonElement root, string key, List<ModProblem> problems)
    {
        if (!root.TryGetProperty(key, out JsonElement value))
        {
            return null;
        }
        return value.ValueKind == JsonValueKind.String ? value.GetString() : Fail(problems, string.Format(CultureInfo.InvariantCulture, NotStringMessage, key));
    }

    private static string? IdOf(string? id, List<ModProblem> problems) => id is null ? null : IdProblem(id) is { } problem ? Fail(problems, problem) : id;

    // Why a text is not a usable mod id (reverse-DNS, not a device name, not one of the mods folder's own names), or null.
    public static string? IdProblem(string id)
    {
        int dot = id.IndexOf('.');
        return id.Length > MaximumIdLength || !IdPattern.IsMatch(id) ? string.Format(CultureInfo.InvariantCulture, IdMessage, id)
            : ModPathRules.IsDeviceName(dot < 0 ? id : id[..dot]) ? string.Format(CultureInfo.InvariantCulture, DeviceIdMessage, id)
            : ModRules.IsReservedId(id) ? string.Format(CultureInfo.InvariantCulture, ReservedIdMessage, id)
            : null;
    }

    private static string? NameOf(string? name, List<ModProblem> problems)
    {
        string? trimmed = name?.Trim();
        return trimmed is null ? null : NameProblem(trimmed) is { } problem ? Fail(problems, problem) : trimmed;
    }

    // The length of a UTF-8 byte order mark at the start of bytes (3) or 0: the one rule eeh-mod.json and a repository's index.json share (review finding 9).
    public static int ByteOrderMarkLength(byte[] bytes) => bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;

    // Why a display name is not usable (empty after trimming, longer than 64, a control character), or null.
    public static string? NameProblem(string name)
    {
        string trimmed = name.Trim();
        return trimmed.Length is 0 or > MaximumNameLength || trimmed.Any(char.IsControl) ? NameMessage : null;
    }

    private static string? VersionOf(string? version, List<ModProblem> problems)
    {
        string? problem = version is null ? null : SemanticVersionRules.Parse(version).Problem;
        return problem is null ? version : Fail(problems, string.Format(CultureInfo.InvariantCulture, VersionMessage, version, problem));
    }

    private static string? GameOf(string? game, List<ModProblem> problems)
    {
        string? problem = game is null ? null : SemanticVersionRules.ParseRange(game).Problem;
        return problem is null ? game : Fail(problems, string.Format(CultureInfo.InvariantCulture, GameMessage, game, problem));
    }

    // A non-empty list of "windows" and "android", each once; the sentence otherwise.
    public static (IReadOnlyList<ModPlatform>? Platforms, string? Problem) PlatformsOf(JsonElement listed)
    {
        if (listed.ValueKind != JsonValueKind.Array || listed.GetArrayLength() is 0 or > 2)
        {
            return (null, PlatformsMessage);
        }
        var platforms = new List<ModPlatform>();
        foreach (JsonElement item in listed.EnumerateArray())
        {
            ModPlatform? platform = item.ValueKind != JsonValueKind.String ? null
                : item.GetString() switch { "windows" => ModPlatform.Windows, "android" => ModPlatform.Android, _ => null };
            if (platform is null || platforms.Contains(platform.Value))
            {
                return (null, PlatformsMessage);
            }
            platforms.Add(platform.Value);
        }
        return (platforms, null);
    }

    private static ModKind? KindOf(string? kind, List<ModProblem> problems)
    {
        ModKind? parsed = kind switch
        {
            "textures" => ModKind.Textures, "assets" => ModKind.Assets, "reshade-preset" => ModKind.ReshadePreset, "config" => ModKind.Config,
            "il-patch" => ModKind.IlPatch, _ => null,
        };
        if (kind is not null && parsed is null)
        {
            problems.Add(Invalid(string.Format(CultureInfo.InvariantCulture, KindMessage, kind)));
        }
        if (parsed == ModKind.IlPatch)
        {
            problems.Add(new ModProblem(ErrorCode.ModUnsupported, CodeModMessage));
        }
        return parsed;
    }

    private static ModClass? ClassOf(string? value, List<ModProblem> problems)
    {
        ModClass? parsed = value switch
        {
            "optional_enhancement" => ModClass.OptionalEnhancement, "qol" => ModClass.Comfort, "gameplay_modification" => ModClass.GameplayModification, _ => null,
        };
        return value is not null && parsed is null ? Fail<ModClass?>(problems, string.Format(CultureInfo.InvariantCulture, ClassMessage, value), null) : parsed;
    }

    // A repository mod needs a sha256 on every file (BUILD_PROMPT 7.2), and the ZIP must hold the id and version the index listed.
    public static IReadOnlyList<ModProblem> RepositoryProblems(ModManifest manifest, string expectedId, string expectedVersion)
    {
        var problems = manifest.Files.Where(file => file.Sha256 is null)
            .Select(file => Invalid(string.Format(CultureInfo.InvariantCulture, NoHashMessage, file.Path))).ToList();
        if (manifest.Id != expectedId || !ModRules.SameVersionFolder(manifest.Version, expectedVersion))
        {
            problems.Add(Invalid(string.Format(CultureInfo.InvariantCulture, IdentityMessage, manifest.Id, manifest.Version, expectedId, expectedVersion)));
        }
        return problems;
    }

    public static ModProblem Invalid(string message) => new(ErrorCode.ModInvalid, message);

    // Records the sentence as a MOD_INVALID problem and returns null (or the given fallback), so a field reader can end in one expression.
    public static string? Fail(List<ModProblem> problems, string message) => Fail<string?>(problems, message, null);

    private static T Fail<T>(List<ModProblem> problems, string message, T fallback)
    {
        problems.Add(Invalid(message));
        return fallback;
    }

    // Keeps the value of a (value, problem) pair, recording the problem when there is one.
    private static T? Collect<T>((T? Value, string? Problem) pair, List<ModProblem> problems) where T : class
    {
        return pair.Problem is null ? pair.Value : Fail<T?>(problems, pair.Problem, null);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by the mod actions, launcher/Core/Rules/RepositoryRules.cs and launcher/Tests/Rules/ModManifestRulesTests.cs)
}
