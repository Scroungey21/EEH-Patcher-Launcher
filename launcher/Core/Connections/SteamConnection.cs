// FILE: launcher/Core/Connections/SteamConnection.cs
// WHAT: Steam, read only: the SteamPath registry value (HKCU\Software\Valve\Steam), steamapps\libraryfolders.vdf, the game's appmanifest_410490.acf and the steamapps\common folders of a library.
// ROLE: Connections
// TALKS TO: launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs
// EDIT HERE: the app id (from the game's steam_appid.txt) and the registry key are the constants in SETUP. Nothing here writes the registry or starts Steam.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.IO;
using Microsoft.Win32;

namespace EEH.Core.Connections;

public static class SteamConnection
{
    public const string AppId = "410490";
    private const string SteamKey = @"Software\Valve\Steam";
    private const string SteamPathValue = "SteamPath";
    private const string AppsFolder = "steamapps";
    private const string CommonFolderName = "common";
    private const string LibraryFoldersFile = "libraryfolders.vdf";
    private static readonly string AppManifestFile = $"appmanifest_{AppId}.acf";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The Steam folder from the registry, with Steam's forward slashes turned into backslashes; null when Steam is not installed or off Windows.
    public static string? SteamFolder()
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(SteamKey);
        string? folder = (key?.GetValue(SteamPathValue) as string)?.Replace('/', '\\');
        DataFolderConnection.AppendLogLine($"SteamConnection.SteamFolder: {folder ?? "no SteamPath value"}");
        return string.IsNullOrWhiteSpace(folder) ? null : folder;
    }

    public static string? ReadLibraryFolders(string steamFolder)
    {
        return ReadText(Path.Combine(steamFolder, AppsFolder, LibraryFoldersFile), nameof(ReadLibraryFolders));
    }

    public static string? ReadAppManifest(string library)
    {
        return ReadText(Path.Combine(library, AppsFolder, AppManifestFile), nameof(ReadAppManifest));
    }

    // <library>\steamapps\common\<name>, the folder an app manifest's installdir points to.
    public static string CommonFolder(string library, string installDirectory)
    {
        return Path.Combine(library, AppsFolder, CommonFolderName, installDirectory);
    }

    // Every <library>\steamapps\common\* folder as a full path; empty when the library or its drive is missing.
    public static IReadOnlyList<string> CommonFolders(string library)
    {
        string common = Path.Combine(library, AppsFolder, CommonFolderName);
        try
        {
            IReadOnlyList<string> folders = Directory.Exists(common) ? Directory.GetDirectories(common) : [];
            DataFolderConnection.AppendLogLine($"SteamConnection.CommonFolders: {folders.Count} folders in {common}");
            return folders;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"SteamConnection.CommonFolders: could not list {common}: {problem.Message}");
            return [];
        }
    }

    // Read through FileSystemConnection.ReadSharedText (shared reading, so Steam may hold the file open); null when missing or unreadable.
    private static string? ReadText(string path, string caller)
    {
        string? text = FileSystemConnection.ReadSharedText(path);
        string outcome = text is not null ? "read" : FileSystemConnection.Exists(path) ? "could not read" : "no file";
        DataFolderConnection.AppendLogLine($"SteamConnection.{caller}: {outcome} {path}");
        return text;
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/InstallActions.cs)
}
