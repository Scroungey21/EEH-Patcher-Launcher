// FILE: launcher/Core/Connections/ReshadeStoreConnection.cs
// WHAT: The launcher's own ReShade files in the data folder (2026-12-13): reshade\installed.json (the record, written durably with its previous copy kept), reshade\latest.json (the newest release found), reshade\operation.json (the journal of a game write in progress), reshade\operation.lock (one ReShade operation at a time), the work folders reshade\work-<stamp>\ (downloads, the extracted files, the kept bytes of replaced game files), a bounded file read and a flushed file write for the setup's archive, and the adoption backups backups\reshade-adopted\<stamp>\ (a user's ReShade files copied and hashed before the launcher manages them).
// ROLE: Connections
// TALKS TO: launcher/Core/Shapes/ReshadeRecord.cs, launcher/Core/Shapes/ReshadeRelease.cs, launcher/Core/Shapes/ReshadeJournal.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/JsonFileConnection.cs, launcher/Core/Connections/ModGameFileConnection.cs
// EDIT HERE: the file and folder names are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.IO;
using EEH.Core.Shapes;

namespace EEH.Core.Connections;

public static class ReshadeStoreConnection
{
    private const string FolderName = "reshade";
    private const string RecordFileName = "installed.json";
    private const string LatestFileName = "latest.json";
    private const string JournalFileName = "operation.json";
    private const string LockFileName = "operation.lock";
    private const string WorkPrefix = "work-";
    private const string BackupsFolderName = "backups";
    private const string AdoptedFolderName = "reshade-adopted";
    private const string Caller = "ReshadeStoreConnection";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static string Folder => Path.Combine(DataFolderConnection.Root, FolderName);

    public static string AdoptedFolder => Path.Combine(DataFolderConnection.Root, BackupsFolderName, AdoptedFolderName);

    public static ReshadeRecord? ReadRecord() => JsonFileConnection.Read<ReshadeRecord>(Path.Combine(Folder, RecordFileName), Caller).Value;

    public static bool WriteRecord(ReshadeRecord record) => JsonFileConnection.WriteDurable(Path.Combine(Folder, RecordFileName), record, keepPrevious: true, Caller + ".WriteRecord");

    // The record deleted after a remove (its previous copy stays as installed.json.previous); true when it is gone.
    public static bool DeleteRecord()
    {
        string path = Path.Combine(Folder, RecordFileName);
        bool gone = !File.Exists(path) || FileSystemConnection.DeleteQuietly(path);
        DataFolderConnection.AppendLogLine($"ReshadeStoreConnection.DeleteRecord: {(gone ? "removed" : "could NOT remove")} {path}");
        return gone;
    }

    public static ReshadeRelease? ReadLatest() => JsonFileConnection.Read<ReshadeRelease>(Path.Combine(Folder, LatestFileName), Caller).Value;

    public static bool WriteLatest(ReshadeRelease latest) => JsonFileConnection.WriteDurable(Path.Combine(Folder, LatestFileName), latest, keepPrevious: false, Caller + ".WriteLatest");

    public static bool JournalExists() => File.Exists(Path.Combine(Folder, JournalFileName));

    public static ReshadeJournal? ReadJournal() => JsonFileConnection.Read<ReshadeJournal>(Path.Combine(Folder, JournalFileName), Caller).Value;

    public static bool WriteJournal(ReshadeJournal journal) => JsonFileConnection.WriteDurable(Path.Combine(Folder, JournalFileName), journal, keepPrevious: false, Caller + ".WriteJournal");

    public static bool DeleteJournal()
    {
        string path = Path.Combine(Folder, JournalFileName);
        return !File.Exists(path) || FileSystemConnection.DeleteQuietly(path);
    }

    // reshade\operation.lock held (deleted on close); null when another ReShade operation holds it.
    public static IDisposable? LockOperation()
    {
        try
        {
            Directory.CreateDirectory(Folder);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"ReshadeStoreConnection.LockOperation: could not make {Folder}: {problem.Message}");
            return null;
        }
        return DataFolderConnection.HoldLockFile(Path.Combine(Folder, LockFileName), Caller + ".LockOperation");
    }

    // A fresh reshade\work-<stamp>\ (full path); null when it cannot be made.
    public static string? CreateWork()
    {
        string work = Path.Combine(Folder, WorkPrefix + DataFolderConnection.UniqueStamp());
        try
        {
            Directory.CreateDirectory(work);
            return work;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"ReshadeStoreConnection.CreateWork: could not make {work}: {problem.Message}");
            return null;
        }
    }

    public static string WorkFile(string work, string name) => Path.Combine(work, name);

    // One work folder removed (only a reshade\work-* folder, never anything else); logged when it stays.
    public static void RemoveWork(string work)
    {
        bool mine = string.Equals(Path.GetDirectoryName(Path.GetFullPath(work)), Path.GetFullPath(Folder), StringComparison.OrdinalIgnoreCase)
            && Path.GetFileName(work).StartsWith(WorkPrefix, StringComparison.Ordinal);
        try
        {
            if (mine && Directory.Exists(work) && !FileSystemConnection.IsLink(work))
            {
                Directory.Delete(work, recursive: true);
            }
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"ReshadeStoreConnection.RemoveWork: could not remove {work}: {problem.Message}");
        }
    }

    // Work folders a killed operation left, removed (the caller holds the lock and keeps the one an unfinished journal still names).
    public static void SweepWork(string? keep)
    {
        foreach (string name in FileSystemConnection.FolderNames(Folder).Where(name => name.StartsWith(WorkPrefix, StringComparison.Ordinal)))
        {
            string work = Path.Combine(Folder, name);
            if (keep is null || !string.Equals(Path.GetFullPath(work), Path.GetFullPath(keep), StringComparison.OrdinalIgnoreCase))
            {
                RemoveWork(work);
            }
        }
    }

    // At most limit bytes of a work file (the downloaded setup); null when it is larger or cannot be read.
    public static byte[]? ReadBounded(string path, long limit)
    {
        try
        {
            return new FileInfo(path).Length > limit ? null : File.ReadAllBytes(path);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"ReshadeStoreConnection.ReadBounded: could not read {path}: {problem.Message}");
            return null;
        }
    }

    // A work file written whole and flushed (the setup's archive, the minimal ReShade.ini); false when it could not be written.
    public static bool WriteBytes(string path, ReadOnlySpan<byte> bytes)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            stream.Write(bytes);
            stream.Flush(flushToDisk: true);
            return true;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"ReshadeStoreConnection.WriteBytes: could not write {path}: {problem.Message}");
            return false;
        }
    }

    // A game file's bytes kept as a work file (streamed, hashed, flushed): its upper-case SHA-256, or null when it could not be read or written.
    public static string? KeepGameFile(string install, string gamePath, string destination)
    {
        (string? sha256, _, string? problem) = FileSystemConnection.WriteHashedFrom(ModGameFileConnection.FullPathOf(install, gamePath), destination);
        DataFolderConnection.AppendLogLine($"ReshadeStoreConnection.KeepGameFile: {gamePath} -> {destination}: {sha256 ?? problem}");
        return sha256;
    }

    // A fresh backups\reshade-adopted\<stamp>\ (its bare name and full path); null when it cannot be made.
    public static (string Name, string Path)? CreateAdoptedBackup()
    {
        string name = DataFolderConnection.UniqueStamp();
        string folder = Path.Combine(AdoptedFolder, name);
        try
        {
            Directory.CreateDirectory(folder);
            return (name, folder);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"ReshadeStoreConnection.CreateAdoptedBackup: could not make {folder}: {problem.Message}");
            return null;
        }
    }

    // Where a game path is kept inside a backup folder (its folders made); null when they cannot be made.
    public static string? BackupPathOf(string backupFolder, string gamePath)
    {
        string path = Path.Combine(backupFolder, gamePath.Replace('/', Path.DirectorySeparatorChar));
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            return path;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"ReshadeStoreConnection.BackupPathOf: could not make the folder of {path}: {problem.Message}");
            return null;
        }
    }

    // The full path of a file kept in an adoption backup (backups\reshade-adopted\<name>\<game path>).
    public static string AdoptedFileOf(string name, string gamePath) => Path.Combine(AdoptedFolder, name, gamePath.Replace('/', Path.DirectorySeparatorChar));

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/ReshadeActions.cs, launcher/Core/Actions/ReshadeInstallActions.cs and launcher/Core/Actions/ReshadeWriteActions.cs)
}
