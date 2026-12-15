// FILE: launcher/Core/Rules/ModFileRules.cs
// WHAT: The list keys of eeh-mod.json (BUILD_PROMPT 7.2): files (1 to 10,000 strict {path, op, sha256?}, paths by launcher/Core/Rules/ModPathRules.cs, no path twice with case ignored), depends (at most 64 ids, each with a range, never the mod itself) and conflicts (at most 64 ids, each once, never the mod itself).
// ROLE: Rules
// TALKS TO: launcher/Core/Rules/AndroidModRules.cs, launcher/Core/Rules/ModManifestRules.cs, launcher/Core/Rules/ModPathRules.cs, launcher/Core/Rules/ModRules.cs, launcher/Core/Rules/SemanticVersionRules.cs, launcher/Core/Shapes/ModFile.cs, launcher/Core/Shapes/ModFileOperation.cs, launcher/Core/Shapes/ModKind.cs, launcher/Core/Shapes/ModProblem.cs
// EDIT HERE: the limits and sentences are in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class ModFileRules
{
    public const int MaximumFiles = 10000;
    public const int MaximumLinks = 64;
    private static readonly IReadOnlyList<string> FileKeys = ["path", "op", "sha256"];
    private static readonly IReadOnlyList<string> RequiredFileKeys = ["path", "op"];
    private static readonly Regex HashPattern = new(@"^[0-9A-Fa-f]{64}\z");
    private const string FilesMessage = "\"files\" must list 1 to 10000 files.";
    private const string FileObjectMessage = "files[{0}] must be an object.";
    private const string FileWhere = "files[{0}]";
    private const string PathTextMessage = "files[{0}] \"path\" must be a text.";
    private const string PathMessage = "The path \"{0}\" {1}.";
    private const string OperationMessage = "files[{0}] \"op\" must be replace or add.";
    private const string HashMessage = "The sha256 of {0} must be 64 hexadecimal characters.";
    private const string TwiceMessage = "The path \"{0}\" is listed twice (case ignored).";
    private const string DependsMessage = "\"depends\" must be an object of at most 64 mod ids, each with a version range.";
    private const string DependsTwiceMessage = "\"depends\" names {0} twice.";
    private const string RangeMessage = "The range for {0}, \"{1}\", {2}.";
    private const string SelfDependMessage = "{0} cannot depend on itself.";
    private const string ConflictsMessage = "\"conflicts\" must be a list of at most 64 mod ids.";
    private const string ConflictsTwiceMessage = "\"conflicts\" names {0} twice.";
    private const string SelfConflictMessage = "{0} cannot conflict with itself.";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The files, or null after recording every problem. kind is null when the kind did not read (then only the syntax and the deny list are checked).
    public static IReadOnlyList<ModFile>? FilesOf(JsonElement listed, ModKind? kind, List<ModProblem> problems)
    {
        if (listed.ValueKind != JsonValueKind.Array || listed.GetArrayLength() is 0 or > MaximumFiles)
        {
            ModManifestRules.Fail(problems, FilesMessage);
            return null;
        }
        int before = problems.Count, index = 0;
        var files = new List<ModFile>();
        var seen = new HashSet<string>(ModRules.PathComparer);
        foreach (JsonElement item in listed.EnumerateArray())
        {
            if (FileOf(item, index++, kind, problems) is { } file)
            {
                if (!seen.Add(file.Path))
                {
                    problems.Add(ModManifestRules.Invalid(Format(TwiceMessage, file.Path)));
                }
                files.Add(file);
            }
        }
        return problems.Count == before ? files : null;
    }

    private static ModFile? FileOf(JsonElement item, int index, ModKind? kind, List<ModProblem> problems)
    {
        if (item.ValueKind != JsonValueKind.Object)
        {
            ModManifestRules.Fail(problems, Format(FileObjectMessage, index));
            return null;
        }
        int before = problems.Count;
        ModManifestRules.KeyProblems(item, Format(FileWhere, index), FileKeys, RequiredFileKeys, problems);
        string? path = PathOf(item, index, kind, problems);
        ModFileOperation? operation = OperationOf(item, index, problems);
        string? hash = HashOf(item, path ?? Format(FileWhere, index), problems);
        return problems.Count == before && path is not null && operation is not null ? new ModFile(path, operation.Value, hash) : null;
    }

    private static string? PathOf(JsonElement item, int index, ModKind? kind, List<ModProblem> problems)
    {
        if (!item.TryGetProperty("path", out JsonElement value))
        {
            return null;
        }
        if (value.ValueKind != JsonValueKind.String)
        {
            return ModManifestRules.Fail(problems, Format(PathTextMessage, index));
        }
        string path = value.GetString()!;
        string? problem = ModPathRules.SyntaxProblem(path) ?? ModPathRules.DeniedProblem(path);
        if (problem is null && kind is ModKind known)
        {
            problem = AndroidModRules.IsPayload(path) ? AndroidModRules.PathProblem(known, path) : ModPathRules.KindProblem(known, path);
        }
        return problem is null ? path : ModManifestRules.Fail(problems, Format(PathMessage, path, problem));
    }

    private static ModFileOperation? OperationOf(JsonElement item, int index, List<ModProblem> problems)
    {
        if (!item.TryGetProperty("op", out JsonElement value))
        {
            return null;
        }
        ModFileOperation? operation = value.ValueKind != JsonValueKind.String ? null
            : value.GetString() switch { "replace" => ModFileOperation.Replace, "add" => ModFileOperation.Addition, _ => null };
        if (operation is null)
        {
            problems.Add(ModManifestRules.Invalid(Format(OperationMessage, index)));
        }
        return operation;
    }

    // The packer's hash upper-cased, null when not given; a value that is not 64 hex characters is a problem.
    private static string? HashOf(JsonElement item, string label, List<ModProblem> problems)
    {
        if (!item.TryGetProperty("sha256", out JsonElement value) || value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }
        string? text = value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        return text is not null && HashPattern.IsMatch(text) ? text.ToUpperInvariant() : ModManifestRules.Fail(problems, Format(HashMessage, label));
    }

    // depends: absent or null is none; otherwise an object of at most 64 valid ids (not the mod's own, each once) with a range each.
    public static IReadOnlyDictionary<string, string> DependsOf(JsonElement root, string? ownId, List<ModProblem> problems)
    {
        var depends = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!root.TryGetProperty("depends", out JsonElement value) || value.ValueKind == JsonValueKind.Null)
        {
            return depends;
        }
        if (value.ValueKind != JsonValueKind.Object || value.EnumerateObject().Count() > MaximumLinks)
        {
            ModManifestRules.Fail(problems, DependsMessage);
            return depends;
        }
        foreach (JsonProperty property in value.EnumerateObject())
        {
            if (DependencyProblem(property, ownId, depends) is { } problem)
            {
                problems.Add(ModManifestRules.Invalid(problem));
                continue;
            }
            depends[property.Name] = property.Value.GetString()!;
        }
        return depends;
    }

    private static string? DependencyProblem(JsonProperty property, string? ownId, Dictionary<string, string> depends)
    {
        string? range = property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString() : null;
        string? rangeProblem = range is null ? DependsMessage : SemanticVersionRules.ParseRange(range).Problem;
        return ModManifestRules.IdProblem(property.Name)
            ?? (property.Name == ownId ? Format(SelfDependMessage, property.Name) : null)
            ?? (depends.ContainsKey(property.Name) ? Format(DependsTwiceMessage, property.Name) : null)
            ?? (rangeProblem is null ? null : range is null ? rangeProblem : Format(RangeMessage, property.Name, range, rangeProblem));
    }

    // conflicts: absent or null is none; otherwise a list of at most 64 valid ids, each once, not the mod's own.
    public static IReadOnlyList<string> ConflictsOf(JsonElement root, string? ownId, List<ModProblem> problems)
    {
        var conflicts = new List<string>();
        if (!root.TryGetProperty("conflicts", out JsonElement value) || value.ValueKind == JsonValueKind.Null)
        {
            return conflicts;
        }
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() > MaximumLinks)
        {
            ModManifestRules.Fail(problems, ConflictsMessage);
            return conflicts;
        }
        foreach (JsonElement item in value.EnumerateArray())
        {
            string? id = item.ValueKind == JsonValueKind.String ? item.GetString() : null;
            string? problem = id is null ? ConflictsMessage
                : ModManifestRules.IdProblem(id) ?? (id == ownId ? Format(SelfConflictMessage, id) : conflicts.Contains(id) ? Format(ConflictsTwiceMessage, id) : null);
            if (problem is not null)
            {
                problems.Add(ModManifestRules.Invalid(problem));
                continue;
            }
            conflicts.Add(id!);
        }
        return conflicts;
    }

    private static string Format(string pattern, params object[] values) => string.Format(CultureInfo.InvariantCulture, pattern, values);

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Rules/ModManifestRules.cs)
}
