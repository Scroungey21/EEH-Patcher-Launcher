// FILE: launcher/Core/Connections/PatchFolderConnection.cs
// WHAT: The data folder's patch\ folder (BUILD_PROMPT 6.5, 7.6): the exclusive operation.lock of repair, remove-patch and rollback (plus the per-install lock in %TEMP%\EEHRestoration-locks\ that holds across data folders), the operation.json journal, the verified.json verify records, the work-* folders the patcher writes into, and patcher.log (the last patcher run, for the Logs screen).
// ROLE: Connections
// TALKS TO: launcher/Core/Shapes/PatchJournal.cs, launcher/Core/Shapes/PatchVerifyRecord.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs
// EDIT HERE: the file and folder names are the constants in SETUP. Every write goes through <file>.writing and a move, so a crash never leaves half a file.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EEH.Core.Shapes;

namespace EEH.Core.Connections;

public static class PatchFolderConnection
{
    private const string FolderName = "patch";
    private const string LockFileName = "operation.lock";
    private const string JournalFileName = "operation.json";
    private const string RecordsFileName = "verified.json";
    private const string RecordsLockFileName = "verified.lock";
    private const string PatcherLogFileName = "patcher.log";
    private const string WorkPrefix = "work-";
    private const string WritingSuffix = ".writing";
    private const string InstallLocksFolderName = "EEHRestoration-locks";
    private const int InstallLockNameLength = 32;
    private const int RecordsLockAttempts = 50;
    private static readonly TimeSpan RecordsLockPause = TimeSpan.FromMilliseconds(100);
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static string Folder => Path.Combine(DataFolderConnection.Root, FolderName);

    public static string LastPatcherLogPath => Path.Combine(Folder, PatcherLogFileName);

    // The exclusive patch\operation.lock (FileShare.None, deleted on close), held for one whole repair, remove-patch or rollback; null when another
    // operation holds it (or it cannot be made). Windows closes it, and so deletes it, when the holding process ends in any way.
    public static IDisposable? LockOperation()
    {
        string path = Path.Combine(Folder, LockFileName);
        try
        {
            Directory.CreateDirectory(Folder);
            var held = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            DataFolderConnection.AppendLogLine($"PatchFolderConnection.LockOperation: holding {path}");
            return held;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"PatchFolderConnection.LockOperation: could not hold {path}: {problem.Message}");
            return null;
        }
    }

    // A second exclusive lock that belongs to the install, not to the data folder: %TEMP%\EEHRestoration-locks\<first 32 hex of SHA-256 of the install's
    // final path, upper case>.lock (FileShare.None, deleted on close), so two eeh-core runs with different EEH_DATA_FOLDER values cannot write one install at
    // once. Nothing is written to the game folder. Null when another operation holds it (or it cannot be made).
    public static IDisposable? LockInstall(string installFinalPath)
    {
        string name = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(installFinalPath.ToUpperInvariant())))[..InstallLockNameLength];
        string path = Path.Combine(Path.GetTempPath(), InstallLocksFolderName, name + ".lock");
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var held = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            DataFolderConnection.AppendLogLine($"PatchFolderConnection.LockInstall: holding {path} for {installFinalPath}");
            return held;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"PatchFolderConnection.LockInstall: could not hold {path} for {installFinalPath}: {problem.Message}");
            return null;
        }
    }

    // True while some process holds operation.lock (a journal next to a held lock is a running operation, not an interrupted one).
    public static bool IsOperationLocked()
    {
        string path = Path.Combine(Folder, LockFileName);
        if (!File.Exists(path))
        {
            return false;
        }
        try
        {
            using var probe = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
            return false;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    // The journal, or null when there is none or it cannot be read (an unreadable one is logged and treated as none).
    public static PatchJournal? ReadJournal()
    {
        return ReadJsonFile<PatchJournal>(Path.Combine(Folder, JournalFileName));
    }

    public static bool WriteJournal(PatchJournal journal)
    {
        return WriteJsonFile(Path.Combine(Folder, JournalFileName), journal);
    }

    public static bool DeleteJournal()
    {
        string path = Path.Combine(Folder, JournalFileName);
        try
        {
            File.Delete(path);
            return true;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"PatchFolderConnection.DeleteJournal: could not delete {path}: {problem.Message}");
            return false;
        }
    }

    // Every verify record; empty when there is no file or it cannot be read.
    public static IReadOnlyList<PatchVerifyRecord> ReadVerifyRecords()
    {
        return ReadJsonFile<List<PatchVerifyRecord>>(Path.Combine(Folder, RecordsFileName)) ?? [];
    }

    // Reads the records, applies change (a pure merge from the rules) and writes the result, all under patch\verified.lock so a verify and a repair
    // never lose each other's record. False when the lock or the write failed (the record is evidence only; nothing else depends on it).
    public static bool UpdateVerifyRecords(Func<IReadOnlyList<PatchVerifyRecord>, IReadOnlyList<PatchVerifyRecord>> change)
    {
        string lockPath = Path.Combine(Folder, RecordsLockFileName);
        for (int attempt = 0; attempt < RecordsLockAttempts; attempt++)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                using var held = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
                return WriteJsonFile(Path.Combine(Folder, RecordsFileName), change(ReadVerifyRecords()));
            }
            catch (IOException)
            {
                Thread.Sleep(RecordsLockPause);
            }
            catch (UnauthorizedAccessException problem)
            {
                DataFolderConnection.AppendLogLine($"PatchFolderConnection.UpdateVerifyRecords: {problem.Message}");
                return false;
            }
        }
        DataFolderConnection.AppendLogLine($"PatchFolderConnection.UpdateVerifyRecords: {lockPath} stayed held; the record was not written");
        return false;
    }

    // A new empty patch\work-<yyyyMMdd-HHmmss>-<8 hex> folder for one patcher run (now is the local time); null when it cannot be made or already exists.
    public static string? CreateWorkFolder(DateTime now)
    {
        string folder = Path.Combine(Folder, $"{WorkPrefix}{now:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..8]}");
        try
        {
            if (Directory.Exists(folder))
            {
                return null;
            }
            Directory.CreateDirectory(folder);
            DataFolderConnection.AppendLogLine($"PatchFolderConnection.CreateWorkFolder: created {folder}");
            return folder;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"PatchFolderConnection.CreateWorkFolder: could not create {folder}: {problem.Message}");
            return null;
        }
    }

    // The names of the work-* folders under patch\ (a killed verify or repair leaves its folder behind; the caller decides which are stale).
    public static IReadOnlyList<string> WorkFolderNames()
    {
        return FileSystemConnection.FolderNames(Folder).Where(name => name.StartsWith(WorkPrefix, StringComparison.Ordinal)).ToList();
    }

    public static string WorkFolderPath(string name) => Path.Combine(Folder, name);

    // Deletes a work folder made by CreateWorkFolder; refuses any folder that is not a work-* folder directly under patch\.
    public static void RemoveWorkFolder(string folder)
    {
        string full = Path.GetFullPath(folder);
        bool ours = string.Equals(Path.GetDirectoryName(full), Path.GetFullPath(Folder), StringComparison.OrdinalIgnoreCase)
            && Path.GetFileName(full).StartsWith(WorkPrefix, StringComparison.Ordinal);
        if (!ours || !Directory.Exists(full))
        {
            return;
        }
        try
        {
            Directory.Delete(full, recursive: true);
            DataFolderConnection.AppendLogLine($"PatchFolderConnection.RemoveWorkFolder: removed {full}");
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"PatchFolderConnection.RemoveWorkFolder: could not remove {full}: {problem.Message}");
        }
    }

    // Keeps the last patcher run's output as patch\patcher.log (the Logs screen's Patcher source).
    public static bool WriteLastPatcherLog(string text)
    {
        return WriteTextFile(LastPatcherLogPath, text);
    }

    private static T? ReadJsonFile<T>(string path) where T : class
    {
        string? text = FileSystemConnection.ReadSharedText(path);
        try
        {
            return text is null ? null : JsonSerializer.Deserialize<T>(text);
        }
        catch (JsonException problem)
        {
            DataFolderConnection.AppendLogLine($"PatchFolderConnection: could not read {path}: {problem.Message}");
            return null;
        }
    }

    private static bool WriteJsonFile<T>(string path, T value)
    {
        return WriteTextFile(path, JsonSerializer.Serialize(value, Indented));
    }

    private static bool WriteTextFile(string path, string text)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(path + WritingSuffix, text);
            File.Move(path + WritingSuffix, path, overwrite: true);
            return true;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"PatchFolderConnection: could not write {path}: {problem.Message}");
            return false;
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/PatchActions.cs, launcher/Core/Actions/PatchWriteActions.cs and launcher/Core/Actions/LogsActions.cs)
}
