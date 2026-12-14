// FILE: launcher/Core/Rules/ExtractNameRules.cs
// WHAT: Names and folders of what extract writes (BUILD_PROMPT 5.6): <Kind>\<container>\<name>.<ext> under the output folder, with Windows-safe names (invalid and control characters become "_", trailing dots and spaces trimmed, at most 80 characters, "unnamed" for an empty name, "_" before a device name such as CON), "__<path id>" on every copy of a name that repeats in one container and kind, and a full path of at most 240 characters.
// ROLE: Rules
// TALKS TO: launcher/Core/Rules/ModPathRules.cs, launcher/Core/Shapes/AssetKind.cs
// EDIT HERE: KindFolders, MaximumNameLength, MinimumNameLength and MaximumPathLength in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class ExtractNameRules
{
    public const int MaximumNameLength = 80;
    public const int MinimumNameLength = 16;
    public const int MaximumPathLength = 240;
    public const int LongestExtension = 6;            // ".bytes"
    private const string UnnamedName = "unnamed";
    private const string AssetsSuffix = ".assets";
    private const string TooLong = "The output folder's path is too long for this file; choose a folder with a shorter path.";
    private static readonly char[] InvalidCharacters = ['<', '>', ':', '"', '/', '\\', '|', '?', '*'];

    private static readonly IReadOnlyDictionary<AssetKind, string> KindFolders = new Dictionary<AssetKind, string>
    {
        [AssetKind.Textures] = "Textures", [AssetKind.Audio] = "Audio", [AssetKind.Models] = "Models", [AssetKind.Text] = "Text", [AssetKind.Fonts] = "Fonts",
    };

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static string KindFolder(AssetKind kind) => KindFolders[kind];

    // The asset file name without ".assets": resources, sharedassets2, level9, mainData.
    public static string Container(string sourceName) =>
        sourceName.EndsWith(AssetsSuffix, StringComparison.Ordinal) ? sourceName[..^AssetsSuffix.Length] : sourceName;

    // A name Windows accepts as one file name (without the extension), cut to maximumLength characters.
    public static string SafeName(string name, int maximumLength = MaximumNameLength)
    {
        var safe = new StringBuilder(name.Length);
        foreach (char character in name)
        {
            safe.Append(character < ' ' || InvalidCharacters.Contains(character) ? '_' : character);
        }
        string text = safe.ToString();
        text = (text.Length > maximumLength ? text[..maximumLength] : text).TrimEnd('.', ' ');
        if (text.Length == 0)
        {
            return UnnamedName;
        }
        return ModPathRules.IsDeviceName(text) ? "_" + text : text;
    }

    // The relative stems (without extension, forward slashes) of one container's objects of one kind, in the order given: names that repeat
    // (case-insensitively, after SafeName) get "__<path id>" on every copy. Depends only on that container's objects, so a filter never renames a file.
    // folderLength is the output folder's full path length; a name is shortened (to MinimumNameLength at least) to keep the full path within the limit.
    public static (IReadOnlyList<string>? Stems, string? Problem) Stems(AssetKind kind, string sourceName, IReadOnlyList<(long PathId, string Name)> objects, int folderLength)
    {
        string prefix = $"{KindFolder(kind)}/{SafeName(Container(sourceName))}/";
        int room = MaximumPathLength - folderLength - 1 - prefix.Length - LongestExtension;
        if (objects.Count > 0 && room < MinimumNameLength)
        {
            return (null, TooLong);
        }
        var repeated = objects.GroupBy(item => SafeName(item.Name, Math.Min(MaximumNameLength, room)), StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var stems = new List<string>(objects.Count);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach ((long pathId, string name) in objects)
        {
            string original = SafeName(name, Math.Min(MaximumNameLength, room));
            string? stem = UniqueStem(used, name, pathId, room, repeated.Contains(original));
            if (stem is null)
            {
                return (null, TooLong);
            }
            stems.Add(prefix + stem);
        }
        return (stems, null);
    }

    private static string? UniqueStem(HashSet<string> used, string name, long pathId, int room, bool repeated)
    {
        string suffix = repeated ? $"__{pathId}" : "";
        for (int collision = 0; room - suffix.Length >= MinimumNameLength; collision++)
        {
            string stem = SafeName(name, Math.Min(MaximumNameLength, room - suffix.Length)) + suffix;
            if (stem.Length <= room && used.Add(stem))
            {
                return stem;
            }
            suffix = $"__{pathId}_{collision + 1}";
        }
        return null;
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Rules/ExtractPlanRules.cs)
}
