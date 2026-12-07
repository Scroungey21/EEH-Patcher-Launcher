// FILE: launcher/Core/Connections/PersistentFolderConnection.cs
// WHAT: The game's LocalLow save folder (%USERPROFILE%\AppData\LocalLow\Zadzen Games\Elements_ Epic Heroes, or EEH_SAVE_FOLDER): whether it exists, the hash of its eeh_local.db, a copy of everything in it except entries named Logs (the SaveGuard export), and the only writes: eeh_local.db put in place through eeh_local.db.eeh-writing and a move, or removed. Nothing else in the folder is ever written.
// ROLE: Connections
// TALKS TO: launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs
// EDIT HERE: the folder, database and Logs names and the variable name are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.IO;

namespace EEH.Core.Connections;

public static class PersistentFolderConnection
{
    public const string DatabaseName = "eeh_local.db";
    private const string FolderVariable = "EEH_SAVE_FOLDER";
    private const string LogsName = "Logs";
    private const string WritingSuffix = ".eeh-writing";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static string RealFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData", "LocalLow", "Zadzen Games", "Elements_ Epic Heroes");

    // The raw EEH_SAVE_FOLDER, read once (null when not set); launcher/Core/Rules/SaveLocationRules.cs decides whether it is usable.
    public static string? RequestedFolder { get; } = Environment.GetEnvironmentVariable(FolderVariable);

    public static bool Exists(string folder) => Directory.Exists(folder);

    public static string DatabasePath(string folder) => Path.Combine(folder, DatabaseName);

    // The SHA-256 of eeh_local.db, null when there is none (or it cannot be read; the caller then compares unequal).
    public static string? DatabaseSha256(string folder) => FileSystemConnection.Sha256OfFile(DatabasePath(folder));

    // Copies every file and folder of folder into target (created), skipping any entry named Logs (case ignored) at any depth and keeping write
    // times (shutil.copytree with ignore_patterns("Logs") in SaveGuard). False on any failure.
    public static bool CopyInto(string folder, string target)
    {
        try
        {
            CopyTree(new DirectoryInfo(folder), target);
            DataFolderConnection.AppendLogLine($"PersistentFolderConnection.CopyInto: copied {folder} (without Logs) to {target}");
            return true;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"PersistentFolderConnection.CopyInto: could not copy {folder} to {target}: {problem.Message}");
            return false;
        }
    }

    private static void CopyTree(DirectoryInfo source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (FileSystemInfo entry in source.EnumerateFileSystemInfos())
        {
            if (string.Equals(entry.Name, LogsName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            string destination = Path.Combine(target, entry.Name);
            if (entry is DirectoryInfo child)
            {
                CopyTree(child, destination);
            }
            else
            {
                File.Copy(entry.FullName, destination, overwrite: false);
            }
        }
    }

    // Puts sourceDatabase in place as folder\eeh_local.db (the folder is created when missing): copied to eeh_local.db.eeh-writing, then moved over.
    public static bool PutDatabase(string sourceDatabase, string folder)
    {
        string target = DatabasePath(folder);
        try
        {
            Directory.CreateDirectory(folder);
            File.Copy(sourceDatabase, target + WritingSuffix, overwrite: true);
            File.Move(target + WritingSuffix, target, overwrite: true);
            DataFolderConnection.AppendLogLine($"PersistentFolderConnection.PutDatabase: {sourceDatabase} -> {target}");
            return true;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"PersistentFolderConnection.PutDatabase: could not write {target}: {problem.Message}");
            return false;
        }
    }

    // Removes folder\eeh_local.db when it is there (a first launch has none); true when it is gone.
    public static bool RemoveDatabase(string folder)
    {
        string target = DatabasePath(folder);
        if (!File.Exists(target))
        {
            return true;
        }
        try
        {
            File.Delete(target);
            DataFolderConnection.AppendLogLine($"PersistentFolderConnection.RemoveDatabase: {target} removed");
            return true;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"PersistentFolderConnection.RemoveDatabase: could not remove {target}: {problem.Message}");
            return false;
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/SaveExportActions.cs and launcher/Core/Actions/SaveWriteActions.cs)
}
