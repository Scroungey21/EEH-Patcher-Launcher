// FILE: launcher/Core/Rules/ArtRules.cs
// WHAT: Pure decisions of extract-art (BUILD_PROMPT 4.4): the files a complete art folder holds, which of them are missing or empty, whether two folders overlap (the art folder must neither lie in the game folder nor hold it), and whether a folder holds only art (only such a folder is ever replaced).
// ROLE: Rules
// TALKS TO: nothing
// EDIT HERE: the art file names are the ...File constants in SETUP, the one place the C# side names them (AppearanceActions reads them from here);
//            ExpectedFiles must match what launcher/Core/Actions/ArtExtractActions.cs writes (art.json is a summary and not required), which launcher/Tests/Rules/ArtRulesTests.cs checks.

// ===== 1. SETUP: imports, settings, connections, tools =====
namespace EEH.Core.Rules;

public static class ArtRules
{
    public const string KeyArtFile = "key-art.jpg";
    public const string KeyArtBlurFile = "key-art-blur.jpg";
    public const string PlayButtonFile = "play-button.png";
    public const string CloseButtonFile = "close-button.png";
    public const string HeroWarriorFile = "hero-warrior.png";
    public const string HeroKnightFile = "hero-knight.png";
    public const string HeroRangerFile = "hero-ranger.png";
    public const string LithosFile = "lithos.ttf";

    // Every file the stage or a later screen reads from the art folder; a folder missing any of them is re-extracted.
    public static readonly IReadOnlyList<string> ExpectedFiles =
    [
        KeyArtFile, KeyArtBlurFile, PlayButtonFile, CloseButtonFile, HeroWarriorFile, HeroKnightFile, HeroRangerFile, LithosFile,
    ];

    // The bridge's summary and the files Windows Explorer may leave in any folder.
    private static readonly IReadOnlyList<string> AllowedExtraFiles = ["art.json", "desktop.ini", "Thumbs.db"];

    private static readonly char[] Separators = ['\\', '/'];

    public static readonly TimeSpan StaleStagingAge = TimeSpan.FromMinutes(10);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The expected files that are absent or empty (size 0), in ExpectedFiles order. Names compare case-insensitively, as Windows does.
    public static IReadOnlyList<string> MissingFiles(IEnumerable<(string Name, long Size)> present)
    {
        var sizes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        foreach ((string name, long size) in present)
        {
            sizes[name] = size;
        }
        return ExpectedFiles.Where(name => !sizes.TryGetValue(name, out long size) || size <= 0).ToList();
    }

    // True when path is folder itself or anything under it. Both are full paths; case and a trailing separator are ignored,
    // and "C:\Game Copy" is not inside "C:\Game".
    public static bool IsInsideFolder(string path, string folder)
    {
        string parent = folder.Replace(Separators[1], Separators[0]).TrimEnd(Separators);
        string child = path.Replace(Separators[1], Separators[0]).TrimEnd(Separators);
        if (string.Equals(child, parent, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        return child.Length > parent.Length
            && child.StartsWith(parent, StringComparison.OrdinalIgnoreCase)
            && child[parent.Length] == Separators[0];
    }

    // True when either path is the other or lies under it: an art folder that holds the install would move the game folder when it is swapped.
    public static bool Overlaps(string first, string second)
    {
        return IsInsideFolder(first, second) || IsInsideFolder(second, first);
    }

    // True when a folder that extract-art would replace (the art folder or its .previous) holds nothing but art: the expected files, the extra
    // files below, and no subfolder. Anything else means the folder is not an art folder, and it is never moved or deleted.
    public static bool HoldsOnlyArt(IEnumerable<string> fileNames, IEnumerable<string> folderNames)
    {
        var allowed = new HashSet<string>(ExpectedFiles.Concat(AllowedExtraFiles), StringComparer.OrdinalIgnoreCase);
        return !folderNames.Any() && fileNames.All(allowed.Contains);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/ToolsActions.cs)
}
