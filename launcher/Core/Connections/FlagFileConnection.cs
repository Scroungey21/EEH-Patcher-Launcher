// FILE: launcher/Core/Connections/FlagFileConnection.cs
// WHAT: The runtime-switch file of a game folder (Phase 5, BUILD_PROMPT 7.7): <install>\eeh_flags.json read (at most 64 KiB, the helper's own limit), written through <file>.writing and a move, deleted; and a kept copy of earlier bytes in <data folder>\backups\flags\<stamp>.json (through .writing and a move, read back) before the file is replaced or deleted (BUILD_PROMPT 6.2). The file name lives only here. The caller (an action) holds the install's lock.
// ROLE: Connections
// TALKS TO: launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs
// EDIT HERE: the file and folder names and the size limit are the constants in SETUP (the name and limit equal OfflineHelper/Flags.cs FileName and MaxFileBytes).

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.IO;

namespace EEH.Core.Connections;

public static class FlagFileConnection
{
    public const string FileName = "eeh_flags.json";
    private const string BackupsFolderName = "backups";
    private const string FlagsFolderName = "flags";
    private const string CopyExtension = ".json";
    private const int MaximumBytes = 64 * 1024;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static string BackupFolder => Path.Combine(DataFolderConnection.Root, BackupsFolderName, FlagsFolderName);

    public static string PathOf(string installFolder) => Path.Combine(installFolder, FileName);

    // Exists false: no file. Exists true with Bytes null: the file is there but cannot be read or is larger than the helper reads (logged).
    public static (bool Exists, byte[]? Bytes) Read(string installFolder)
    {
        string path = PathOf(installFolder);
        if (!File.Exists(path))
        {
            return (false, null);
        }
        try
        {
            var size = new FileInfo(path).Length;
            return size > MaximumBytes ? Unreadable(path, $"{size} bytes, more than {MaximumBytes}") : (true, File.ReadAllBytes(path));
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            return Unreadable(path, problem.Message);
        }
    }

    private static (bool Exists, byte[]? Bytes) Unreadable(string path, string why)
    {
        DataFolderConnection.AppendLogLine($"FlagFileConnection.Read: {path} cannot be read: {why}");
        return (true, null);
    }

    // The file written whole: <file>.writing, then moved over the file. False (logged, the .writing removed) on any failure.
    public static bool Write(string installFolder, byte[] bytes)
    {
        string path = PathOf(installFolder);
        bool written = WriteThroughMove(path, bytes);
        DataFolderConnection.AppendLogLine($"FlagFileConnection.Write: {path}: {(written ? $"{bytes.Length} bytes written" : "NOT written")}");
        return written;
    }

    // Keeps bytes as backups\flags\<stamp>.json and reads them back; the kept path, or null when it could not be kept (logged).
    public static string? KeepCopy(byte[] bytes)
    {
        string target = Path.Combine(BackupFolder, DataFolderConnection.UniqueStamp() + CopyExtension);
        bool kept = WriteThroughMove(target, bytes) && SameBytes(target, bytes);
        DataFolderConnection.AppendLogLine($"FlagFileConnection.KeepCopy: {bytes.Length} bytes {(kept ? "kept as" : "could NOT be kept as")} {target}");
        return kept ? target : null;
    }

    // Deletes the file; true when it is gone afterwards (also when it was never there).
    public static bool Delete(string installFolder)
    {
        string path = PathOf(installFolder);
        try
        {
            File.Delete(path);
            DataFolderConnection.AppendLogLine($"FlagFileConnection.Delete: {path} deleted");
            return true;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"FlagFileConnection.Delete: could not delete {path}: {problem.Message}");
            return false;
        }
    }

    // True when the file holds exactly these bytes.
    public static bool SameBytes(string path, byte[] bytes)
    {
        try
        {
            return File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // FileSystemConnection's one atomic byte write (.writing, then a move; the .writing removed on failure), logged here and answered as a bool.
    private static bool WriteThroughMove(string path, byte[] bytes)
    {
        try
        {
            FileSystemConnection.WriteBytesAtomic(path, bytes);
            return true;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"FlagFileConnection: could not write {path}: {problem.Message}");
            return false;
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/FlagFileActions.cs)
}
