// FILE: launcher/Core/Connections/UnityAssetFileConnection.cs
// WHAT: The game's Unity asset files, read only (BUILD_PROMPT 5.6): lists the asset files of an epic_Data folder (mainData, level<n>, sharedassets<n>.assets, resources.assets) and reads a byte range of one. Every open is FileAccess.Read with FileShare.Read, held for that one read and closed, so a game file is never opened for writing or locked against the game.
// ROLE: Connections
// TALKS TO: launcher/Core/Connections/DataFolderConnection.cs
// EDIT HERE: which file names count as asset files is IsAssetFileName; Resources\ (Unity's built-in assets), *.orig and *.aa_orig copies and links are never listed.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.IO;

namespace EEH.Core.Connections;

public static class UnityAssetFileConnection
{
    private const string LevelPrefix = "level";
    private const string SharedPrefix = "sharedassets";
    private const string AssetsSuffix = ".assets";
    private static readonly string[] PlainNames = ["mainData", "resources.assets"];

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The asset file names directly in dataFolder, in ordinal name order; empty when the folder cannot be listed. Links (reparse points) are left out.
    public static IReadOnlyList<string> GameAssetFiles(string dataFolder)
    {
        try
        {
            return new DirectoryInfo(dataFolder).EnumerateFiles()
                .Where(file => !file.Attributes.HasFlag(FileAttributes.ReparsePoint) && IsAssetFileName(file.Name))
                .Select(file => file.Name)
                .Order(StringComparer.Ordinal)
                .ToList();
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"UnityAssetFileConnection.GameAssetFiles: could not list {dataFolder}: {problem.Message}");
            return [];
        }
    }

    // mainData, resources.assets, level<digits> and sharedassets<digits>.assets; nothing else (no .orig, .aa_orig, .resS or log file).
    public static bool IsAssetFileName(string name)
    {
        if (PlainNames.Contains(name, StringComparer.Ordinal))
        {
            return true;
        }
        if (name.StartsWith(LevelPrefix, StringComparison.Ordinal))
        {
            return AllDigits(name[LevelPrefix.Length..]);
        }
        return name.StartsWith(SharedPrefix, StringComparison.Ordinal) && name.EndsWith(AssetsSuffix, StringComparison.Ordinal)
            && AllDigits(name[SharedPrefix.Length..^AssetsSuffix.Length]);
    }

    private static bool AllDigits(string text) => text.Length > 0 && text.All(char.IsAsciiDigit);

    // The full path of an asset file in the data folder.
    public static string PathOf(string dataFolder, string name) => Path.Combine(dataFolder, name);

    // The file's length, or null when it cannot be read.
    public static long? Length(string path)
    {
        try
        {
            return new FileInfo(path).Length;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // count bytes from start, through one short-lived read-only handle that lets others read too; null (and one log line) when the read fails.
    public static byte[]? ReadBytes(string path, long start, int count)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.None);
            stream.Position = start;
            var bytes = new byte[count];
            stream.ReadExactly(bytes);
            return bytes;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"UnityAssetFileConnection.ReadBytes: could not read {count} bytes at {start} of {path}: {problem.Message}");
            return null;
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/AssetReadActions.cs)
}
