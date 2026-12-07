// FILE: launcher/Core/Rules/XapkManifestRules.cs
// WHAT: Parses an XAPK's manifest.json text (BUILD_PROMPT 5.1 source 2): xapk_version 1 or 2, package_name, version_code (a string or a number), version_name, the expansions list and the split_apks list; everything else is ignored. Returns the XapkManifest or one plain problem sentence. Pure: the text is passed in.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/XapkManifest.cs, launcher/Core/Shapes/XapkExpansion.cs, launcher/Core/Shapes/XapkSplit.cs
// EDIT HERE: the key names and sentences are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using System.Text.Json;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class XapkManifestRules
{
    public const int MaximumBytes = 1024 * 1024;
    public const string EntryName = "manifest.json";
    private const string NotJson = "its manifest.json is not a JSON object";
    private const string NoFormat = "its manifest.json has no xapk_version 1 or 2";
    private const string NoPackage = "its manifest.json does not name its package (package_name)";
    private const string NoVersionCode = "its manifest.json has no version_code above 0";
    private const string NoVersionName = "its manifest.json has no version_name";
    private const string BadExpansion = "its manifest.json lists an expansion without a file";
    private const string BadSplit = "its manifest.json lists a split APK without a file";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The manifest, or the problem (the caller puts the XAPK's name in front).
    public static (XapkManifest? Manifest, string? Problem) Parse(string text)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(text);
            return document.RootElement.ValueKind == JsonValueKind.Object ? ParseObject(document.RootElement) : (null, NotJson);
        }
        catch (JsonException)
        {
            return (null, NotJson);
        }
    }

    private static (XapkManifest? Manifest, string? Problem) ParseObject(JsonElement root)
    {
        int? format = PositiveInt(root, "xapk_version");
        string? package = Text(root, "package_name");
        int? code = PositiveInt(root, "version_code");
        string? versionName = Text(root, "version_name");
        string? problem = format is not (1 or 2) ? NoFormat
            : string.IsNullOrWhiteSpace(package) ? NoPackage
            : code is null ? NoVersionCode
            : string.IsNullOrWhiteSpace(versionName) ? NoVersionName
            : null;
        if (problem is not null)
        {
            return (null, problem);
        }
        IReadOnlyList<XapkExpansion>? expansions = ListOf(root, "expansions", item => Text(item, "file") is { Length: > 0 } file
            ? new XapkExpansion(file, Text(item, "install_location"), Text(item, "install_path")) : null);
        IReadOnlyList<XapkSplit>? splits = ListOf(root, "split_apks", item => Text(item, "file") is { Length: > 0 } file
            ? new XapkSplit(file, Text(item, "id") ?? string.Empty) : null);
        return expansions is null ? (null, BadExpansion)
            : splits is null ? (null, BadSplit)
            : (new XapkManifest(format ?? 0, package!, code ?? 0, versionName!, expansions, splits), null);
    }

    // The items of an optional array of objects; empty when the key is absent, null when an item is not an object or has no file.
    private static IReadOnlyList<T>? ListOf<T>(JsonElement root, string key, Func<JsonElement, T?> read)
        where T : class
    {
        if (!root.TryGetProperty(key, out JsonElement list) || list.ValueKind == JsonValueKind.Null)
        {
            return [];
        }
        if (list.ValueKind != JsonValueKind.Array)
        {
            return null;
        }
        var items = new List<T>();
        foreach (JsonElement item in list.EnumerateArray())
        {
            T? value = item.ValueKind == JsonValueKind.Object ? read(item) : null;
            if (value is null)
            {
                return null;
            }
            items.Add(value);
        }
        return items;
    }

    private static string? Text(JsonElement owner, string key)
    {
        return owner.TryGetProperty(key, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }

    // A number or a decimal string ("914") that is a whole number above 0; null otherwise.
    private static int? PositiveInt(JsonElement owner, string key)
    {
        if (!owner.TryGetProperty(key, out JsonElement value))
        {
            return null;
        }
        int parsed = 0;
        bool read = value.ValueKind == JsonValueKind.Number ? value.TryGetInt32(out parsed)
            : value.ValueKind == JsonValueKind.String && int.TryParse(value.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out parsed);
        return read && parsed > 0 ? parsed : null;
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/AndroidSourceActions.cs)
}
