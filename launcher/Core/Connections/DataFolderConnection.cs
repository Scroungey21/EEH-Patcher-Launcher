// FILE: launcher/Core/Connections/DataFolderConnection.cs
// WHAT: The launcher data folder %LOCALAPPDATA%\EEHRestoration\ (BUILD_PROMPT 7.6): reads files from its art\ folder and appends lines to launcher.log.
// ROLE: Connections
// TALKS TO: nothing
// EDIT HERE: the folder and file names are the constants in SETUP; this is the only file that knows where the data folder is.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Diagnostics;
using System.IO;

namespace EEH.Core.Connections;

public static class DataFolderConnection
{
    private const string FolderName = "EEHRestoration";
    private const string ArtFolderName = "art";
    private const string LogFileName = "launcher.log";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static string Root =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), FolderName);

    public static string ArtFolder => Path.Combine(Root, ArtFolderName);

    // Reads one art file whole, so no file stays open; null when the file is missing or unreadable (the caller degrades).
    public static byte[]? ReadArtFile(string fileName)
    {
        string path = Path.Combine(ArtFolder, fileName);
        if (!File.Exists(path))
        {
            AppendLogLine($"DataFolderConnection.ReadArtFile: {path} is missing");
            return null;
        }
        try
        {
            byte[] bytes = File.ReadAllBytes(path);
            AppendLogLine($"DataFolderConnection.ReadArtFile: read {path} ({bytes.Length} bytes)");
            return bytes;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            AppendLogLine($"DataFolderConnection.ReadArtFile: could not read {path}: {problem.Message}");
            return null;
        }
    }

    // One plain line to launcher.log and to the debug output (BUILD_PROMPT 9 Logging).
    public static void AppendLogLine(string text)
    {
        string line = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz} {text}";
        Debug.WriteLine(line);
        try
        {
            Directory.CreateDirectory(Root);
            File.AppendAllText(Path.Combine(Root, LogFileName), line + Environment.NewLine);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine($"DataFolderConnection.AppendLogLine: could not write {LogFileName}: {problem.Message}");
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/AppearanceActions.cs)
}
