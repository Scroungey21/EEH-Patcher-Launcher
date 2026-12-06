// FILE: launcher/Core/Connections/GameFolderConnection.cs
// WHAT: The game install folder's layout (epic.exe, epic_Data, mainData, the Managed DLLs, output_log.txt, restoration\, _TextureUpscale\upscaled_png): finds those files and reads them through the file-system connection. Read only: nothing here writes, renames or deletes.
// ROLE: Connections
// TALKS TO: launcher/Core/Connections/FileSystemConnection.cs
// EDIT HERE: the folder and file names are the constants in SETUP. LocalPath is the one gate from a game-relative path to a real one.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.IO;

namespace EEH.Core.Connections;

public static class GameFolderConnection
{
    public const string ExecutableName = "epic.exe";
    public const string DataFolderName = "epic_Data";
    public const string LiveAssemblyPath = "epic_Data/Managed/Assembly-CSharp.dll";
    public const string OriginalAssemblyPath = "epic_Data/Managed/Assembly-CSharp.dll.orig";
    public const string HelperPath = "epic_Data/Managed/EEHOffline.dll";
    private const string MainDataPath = "epic_Data/mainData";
    private const string OutputLogPathInside = "epic_Data/output_log.txt";
    private const string RestorationFolderName = "restoration";
    private const string UpscaledFolderPath = "_TextureUpscale/upscaled_png";
    private const string SecretFileName = "re-agent.yaml";
    private const int DataHeaderLength = 64;
    private const int ExecutableStartLength = 4096;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The folder as an absolute path without a trailing separator, so the same folder always prints the same way; null for an unusable path.
    public static string? FullFolder(string folder)
    {
        try
        {
            string full = Path.GetFullPath(folder.Trim());
            string trimmed = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return trimmed.Length == 0 || trimmed.EndsWith(':') ? full : trimmed;
        }
        catch (Exception problem) when (problem is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    // A folder is an install when it holds epic.exe and an epic_Data folder.
    public static bool IsInstall(string folder)
    {
        return File.Exists(Path.Combine(folder, ExecutableName)) && Directory.Exists(Path.Combine(folder, DataFolderName));
    }

    // Game-relative "a/b/c" to "<install>\a\b\c". Refuses rooted paths, "." or ".." segments and the secret re-agent.yaml (ArgumentException).
    public static string LocalPath(string install, string gameRelative)
    {
        string[] segments = gameRelative.Split('/', '\\');
        bool unsafePath = Path.IsPathRooted(gameRelative) || gameRelative.Contains(':')
            || segments.Any(segment => segment.Length == 0 || segment == "." || segment == "..");
        if (unsafePath)
        {
            throw new ArgumentException($"Not a game-relative path: {gameRelative}");
        }
        if (string.Equals(segments[^1], SecretFileName, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"{SecretFileName} is never read.");
        }
        return Path.Combine([install, .. segments]);
    }

    // The first 64 bytes of epic_Data\mainData (the Unity serialized-file header).
    public static byte[] ReadDataHeader(string install)
    {
        return FileSystemConnection.ReadStart(LocalPath(install, MainDataPath), DataHeaderLength);
    }

    // The first 4096 bytes of epic.exe (DOS and PE headers).
    public static byte[] ReadExecutableStart(string install)
    {
        return FileSystemConnection.ReadStart(Path.Combine(install, ExecutableName), ExecutableStartLength);
    }

    // <install>\restoration when it exists: the development copy's baseline, deploy backups, staging and verify runs.
    public static string? RestorationFolder(string install)
    {
        string folder = Path.Combine(install, RestorationFolderName);
        return Directory.Exists(folder) ? folder : null;
    }

    public static string? Sha256OfGameFile(string install, string gameRelative)
    {
        return FileSystemConnection.Sha256OfFile(LocalPath(install, gameRelative));
    }

    public static long? SizeOfGameFile(string install, string gameRelative)
    {
        return FileSystemConnection.SizeOf(LocalPath(install, gameRelative));
    }

    // Whether the file is there at all (a file that gave no hash may exist but be locked or denied).
    public static bool GameFileExists(string install, string gameRelative)
    {
        return FileSystemConnection.Exists(LocalPath(install, gameRelative));
    }

    public static string OutputLogPath(string install)
    {
        return LocalPath(install, OutputLogPathInside);
    }

    // <install>\epic_Data, the folder the art bridge reads.
    public static string DataFolder(string install)
    {
        return Path.Combine(install, DataFolderName);
    }

    // <install>\_TextureUpscale\upscaled_png when it exists (the 4x texture exports of this development copy), else null.
    public static string? UpscaledFolder(string install)
    {
        string folder = LocalPath(install, UpscaledFolderPath);
        return Directory.Exists(folder) ? folder : null;
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/InstallActions.cs, launcher/Core/Actions/PatchActions.cs and launcher/Core/Actions/ToolsActions.cs)
}
