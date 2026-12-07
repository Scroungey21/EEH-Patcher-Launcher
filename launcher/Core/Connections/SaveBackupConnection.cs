// FILE: launcher/Core/Connections/SaveBackupConnection.cs
// WHAT: The data folder's save backups (BUILD_PROMPT 7.6): backups\saves\<profile id>\<id>\ and backups\deleted-profiles\<profile id>\<id>\ (each a SaveGuard-layout folder with backup.json), written through <id>.writing and a rename, listed, moved in from a profile's stored slot, and removed (only inside those two roots); plus the work\ folder of rewritten import copies and check exports.
// ROLE: Connections
// TALKS TO: launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs
// EDIT HERE: the folder names are the constants in SETUP; Remove refuses anything outside SavesRoot and DeletedRoot (IsInsideRoots).

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.IO;

namespace EEH.Core.Connections;

public static class SaveBackupConnection
{
    private const string BackupsFolderName = "backups";
    private const string SavesFolderName = "saves";
    private const string DeletedFolderName = "deleted-profiles";
    private const string WorkFolderName = "work";
    private const string WorkPrefix = "save-";
    private const string WritingSuffix = ".writing";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static string SavesRoot => Path.Combine(DataFolderConnection.Root, BackupsFolderName, SavesFolderName);

    public static string DeletedRoot => Path.Combine(DataFolderConnection.Root, BackupsFolderName, DeletedFolderName);

    public static string WorkRoot => Path.Combine(DataFolderConnection.Root, WorkFolderName);

    public static string FolderOf(string profileId, string id) => Path.Combine(SavesRoot, profileId, id);

    public static string DeletedFolderOf(string profileId, string id) => Path.Combine(DeletedRoot, profileId, id);

    // The finished backup folder names of one profile (no .writing ones); the caller keeps the valid ids.
    public static IReadOnlyList<string> BackupIds(string profileId) => Finished(Path.Combine(SavesRoot, profileId));

    // Every name in use in a profile's backups, .writing ones without their suffix (a new id must collide with neither).
    public static IReadOnlyList<string> TakenIds(string profileId) => Taken(Path.Combine(SavesRoot, profileId));

    public static IReadOnlyList<string> DeletedTakenIds(string profileId) => Taken(Path.Combine(DeletedRoot, profileId));

    // Every finished deleted-profile backup as (profile folder name, backup folder name); the caller keeps the valid ones.
    public static IReadOnlyList<(string ProfileId, string Id)> DeletedBackups()
    {
        return FileSystemConnection.FolderNames(DeletedRoot)
            .SelectMany(profileId => Finished(Path.Combine(DeletedRoot, profileId)).Select(id => (profileId, id)))
            .ToList();
    }

    private static IReadOnlyList<string> Finished(string folder)
    {
        return FileSystemConnection.FolderNames(folder).Where(name => !name.EndsWith(WritingSuffix, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    private static IReadOnlyList<string> Taken(string folder)
    {
        return FileSystemConnection.FolderNames(folder)
            .Select(name => name.EndsWith(WritingSuffix, StringComparison.OrdinalIgnoreCase) ? name[..^WritingSuffix.Length] : name)
            .ToList();
    }

    // Makes <folder>.writing (empty) for a backup about to be written; null when it or the finished folder already exists or it cannot be made.
    public static string? BeginWriting(string folder)
    {
        string writing = folder + WritingSuffix;
        if (!IsInsideRoots(folder) || Directory.Exists(writing) || Directory.Exists(folder))
        {
            DataFolderConnection.AppendLogLine($"SaveBackupConnection.BeginWriting: refused {writing}");
            return null;
        }
        return Create(writing) ? writing : null;
    }

    // Renames <folder>.writing to <folder>.
    public static bool FinishWriting(string writing, string folder)
    {
        return MoveFolder(writing, folder, "FinishWriting");
    }

    // Moves a folder of the data folder (a profile's stored slot) to a backup folder; both must lie in the data folder, the target must not exist.
    public static bool MoveInto(string source, string folder)
    {
        if (!IsInside(source, DataFolderConnection.Root) || !IsInsideRoots(folder))
        {
            DataFolderConnection.AppendLogLine($"SaveBackupConnection.MoveInto: refused {source} -> {folder}");
            return false;
        }
        return MoveFolder(source, folder, "MoveInto");
    }

    private static bool MoveFolder(string source, string target, string caller)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            Directory.Move(source, target);
            DataFolderConnection.AppendLogLine($"SaveBackupConnection.{caller}: {source} -> {target}");
            return true;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"SaveBackupConnection.{caller}: could not move {source} to {target}: {problem.Message}");
            return false;
        }
    }

    // Deletes a backup folder (or its .writing folder) for good; refuses anything outside backups\saves\ and backups\deleted-profiles\. An emptied
    // profile folder above it is removed too.
    public static bool Remove(string folder)
    {
        if (!IsInsideRoots(folder))
        {
            DataFolderConnection.AppendLogLine($"SaveBackupConnection.Remove: refused {folder}");
            return false;
        }
        bool removed = Delete(folder);
        string parent = Path.GetDirectoryName(Path.GetFullPath(folder))!;
        if (removed && Directory.Exists(parent) && !Directory.EnumerateFileSystemEntries(parent).Any())
        {
            Delete(parent);
        }
        return removed;
    }

    // Deletes the .writing folders a killed run left in either root.
    public static void RemoveStaleWriting()
    {
        foreach (string root in new[] { SavesRoot, DeletedRoot })
        {
            foreach (string profileId in FileSystemConnection.FolderNames(root))
            {
                foreach (string name in FileSystemConnection.FolderNames(Path.Combine(root, profileId)).Where(name => name.EndsWith(WritingSuffix, StringComparison.OrdinalIgnoreCase)))
                {
                    Delete(Path.Combine(root, profileId, name));
                }
            }
        }
    }

    // A new empty work\save-<yyyyMMdd-HHmmss>-<8 hex> folder (now is the local time); null when it cannot be made.
    public static string? CreateWorkFolder(DateTime now)
    {
        string folder = Path.Combine(WorkRoot, $"{WorkPrefix}{now:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..8]}");
        return !Directory.Exists(folder) && Create(folder) ? folder : null;
    }

    public static string WorkFile(string workFolder, string name) => Path.Combine(workFolder, name);

    // Deletes a work folder made by CreateWorkFolder; anything else is left alone.
    public static void RemoveWorkFolder(string folder)
    {
        string full = Path.GetFullPath(folder);
        bool ours = string.Equals(Path.GetDirectoryName(full), Path.GetFullPath(WorkRoot), StringComparison.OrdinalIgnoreCase)
            && Path.GetFileName(full).StartsWith(WorkPrefix, StringComparison.Ordinal);
        if (ours)
        {
            Delete(full);
        }
    }

    // Deletes save-* work folders last written longer ago than olderThan (a killed run's leftovers; a live run lasts seconds).
    public static void RemoveStaleWork(TimeSpan olderThan)
    {
        foreach (string name in FileSystemConnection.FolderNames(WorkRoot).Where(name => name.StartsWith(WorkPrefix, StringComparison.Ordinal)))
        {
            string folder = Path.Combine(WorkRoot, name);
            if (DateTime.UtcNow - Directory.GetLastWriteTimeUtc(folder) > olderThan)
            {
                Delete(folder);
            }
        }
    }

    private static bool IsInsideRoots(string folder)
    {
        return IsInside(folder, SavesRoot) || IsInside(folder, DeletedRoot);
    }

    // True when folder lies strictly below root (full paths, backslash boundary, case ignored).
    private static bool IsInside(string folder, string root)
    {
        string full = Path.GetFullPath(folder).TrimEnd('\\');
        string top = Path.GetFullPath(root).TrimEnd('\\') + "\\";
        return full.StartsWith(top, StringComparison.OrdinalIgnoreCase) && full.Length > top.Length && !full.Contains(@"\..\", StringComparison.Ordinal);
    }

    private static bool Create(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            return true;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"SaveBackupConnection: could not create {folder}: {problem.Message}");
            return false;
        }
    }

    private static bool Delete(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
                DataFolderConnection.AppendLogLine($"SaveBackupConnection: removed {folder}");
            }
            return true;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"SaveBackupConnection: could not remove {folder}: {problem.Message}");
            return false;
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by the save and profile actions)
}
