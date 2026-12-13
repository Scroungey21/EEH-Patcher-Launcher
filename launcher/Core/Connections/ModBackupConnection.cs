// FILE: launcher/Core/Connections/ModBackupConnection.cs
// WHAT: The mods' backups in the launcher's data folder (Phase 6, BUILD_PROMPT 6.2, critique C1 and M2): the content-addressed originals backups\mods\originals\<SHA-256> (written as .writing, flushed, hash-checked, renamed) with index.json ({sha256: [game paths]}, appended durably at each capture); the set-aside files backups\mods\displaced\<stamp>\<game path> with displaced.json; and a mods record set aside in backups\mods\records\<stamp>\. Nothing here is pruned automatically.
// ROLE: Connections
// TALKS TO: launcher/Core/Shapes/DisplacedEntry.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/JsonFileConnection.cs
// EDIT HERE: the folder and file names are the constants in SETUP; a blob's name is its upper-case SHA-256, and DeployedOriginal.Backup is BlobName's data-folder-relative path.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.IO;
using System.Text.RegularExpressions;
using EEH.Core.Shapes;

namespace EEH.Core.Connections;

public static class ModBackupConnection
{
    public const string OriginalsRelative = "backups/mods/originals";
    private const string DisplacedRelative = "backups/mods/displaced";
    public const string RecordsRelative = "backups/mods/records";
    private const string IndexFileName = "index.json";
    private const string DisplacedFileName = "displaced.json";
    private const string WritingSuffix = ".writing";
    private static readonly Regex BlobName = new("^[0-9A-F]{64}$");

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static string OriginalsFolder => Combined(OriginalsRelative);

    public static string DisplacedFolder => Combined(DisplacedRelative);

    private static string Combined(string relative) => Path.Combine([DataFolderConnection.Root, .. relative.Split('/')]);

    // The data-folder-relative name an entry records (DeployedOriginal.Backup) and the full path of a blob.
    public static string BlobRelative(string sha256) => $"{OriginalsRelative}/{sha256.ToUpperInvariant()}";

    public static string BlobPath(string sha256) => Path.Combine(OriginalsFolder, sha256.ToUpperInvariant());

    public static bool BlobExists(string sha256) => FileSystemConnection.Exists(BlobPath(sha256));

    public static long? BlobSize(string sha256) => FileSystemConnection.SizeOf(BlobPath(sha256));

    // The blobs in the store (names that are a SHA-256); empty while the folder is missing.
    public static IReadOnlyList<string> BlobHashes() => FileSystemConnection.FileSizes(OriginalsFolder).Select(file => file.Name).Where(name => BlobName.IsMatch(name)).ToList();

    // Copies the live file into the store as <SHA-256>, unless a blob with exactly those bytes is there: written to .writing, flushed, its hash compared
    // with expectedSha256 before the rename. The size, or the plain reason.
    public static (long Size, string? Problem) CaptureOriginal(string liveFile, string expectedSha256)
    {
        string blob = BlobPath(expectedSha256);
        if (FileSystemConnection.Sha256OfFile(blob) is { } present && string.Equals(present, expectedSha256, StringComparison.OrdinalIgnoreCase))
        {
            return (FileSystemConnection.SizeOf(blob) ?? 0, null);
        }
        string writing = blob + WritingSuffix;
        try
        {
            Directory.CreateDirectory(OriginalsFolder);
            (string? hash, long size, string? problem) = FileSystemConnection.WriteHashedFrom(liveFile, writing);
            if (hash is null || !string.Equals(hash, expectedSha256, StringComparison.OrdinalIgnoreCase))
            {
                FileSystemConnection.DeleteQuietly(writing);
                return (0, problem ?? "the file changed while it was being kept");
            }
            File.Move(writing, blob, overwrite: true);
            DataFolderConnection.AppendLogLine($"ModBackupConnection.CaptureOriginal: kept {liveFile} as {blob} ({size} bytes)");
            return (size, null);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            FileSystemConnection.DeleteQuietly(writing);
            DataFolderConnection.AppendLogLine($"ModBackupConnection.CaptureOriginal: could not keep {liveFile}: {problem.Message}");
            return (0, problem.Message);
        }
    }

    // Deletes one blob (the caller proved nothing references it and its path holds those bytes again) and its index.json line; true when it is gone.
    // A crash between the two leaves an index line without a blob, which every reader ignores (BlobExists).
    public static bool DeleteBlob(string sha256)
    {
        bool gone = FileSystemConnection.DeleteQuietly(BlobPath(sha256)) && !File.Exists(BlobPath(sha256));
        DataFolderConnection.AppendLogLine($"ModBackupConnection.DeleteBlob: {(gone ? "removed" : "could NOT remove")} {BlobPath(sha256)}");
        (IReadOnlyDictionary<string, IReadOnlyList<string>>? index, bool unreadable) = gone ? ReadIndex() : (null, false);
        if (index is not null && !unreadable && index.ContainsKey(sha256))
        {
            WriteJson(IndexPath, index.Where(pair => !string.Equals(pair.Key, sha256, StringComparison.OrdinalIgnoreCase))
                .OrderBy(pair => pair.Key, StringComparer.Ordinal).ToDictionary(pair => pair.Key, pair => pair.Value));
        }
        return gone;
    }

    public static string IndexPath => Path.Combine(OriginalsFolder, IndexFileName);

    // index.json: (map, false) when it reads or is missing (empty map), (null, true) when it is there but does not parse, or holds a null list or path
    // or a hash twice in different case (what else a line must be is launcher/Core/Rules/ModRecordRules.cs IndexProblem).
    public static (IReadOnlyDictionary<string, IReadOnlyList<string>>? Index, bool Unreadable) ReadIndex()
    {
        (Dictionary<string, List<string>>? read, bool unreadable) = JsonFileConnection.Read<Dictionary<string, List<string>>>(IndexPath, "ModBackupConnection.ReadIndex");
        if (unreadable || (read is not null && (read.Values.Any(paths => paths is null || paths.Any(path => path is null))
            || read.Keys.Distinct(StringComparer.OrdinalIgnoreCase).Count() != read.Count)))
        {
            return (null, true);
        }
        return ((read ?? []).ToDictionary(pair => pair.Key.ToUpperInvariant(), pair => (IReadOnlyList<string>)pair.Value, StringComparer.OrdinalIgnoreCase), false);
    }

    // Writes index.json whole (a set-aside index rebuilt from the record); false when Windows refuses.
    public static bool WriteIndex(IReadOnlyDictionary<string, IReadOnlyList<string>> index)
    {
        return WriteJson(IndexPath, index.OrderBy(pair => pair.Key, StringComparer.Ordinal).ToDictionary(pair => pair.Key.ToUpperInvariant(), pair => pair.Value));
    }

    // Adds one (hash, game path) line to index.json and writes it durably; false when the index does not read or cannot be written.
    public static bool AppendIndex(string sha256, string gamePath)
    {
        (IReadOnlyDictionary<string, IReadOnlyList<string>>? index, bool unreadable) = ReadIndex();
        if (index is null || unreadable)
        {
            return false;
        }
        var changed = index.ToDictionary(pair => pair.Key, pair => pair.Value.ToList(), StringComparer.OrdinalIgnoreCase);
        List<string> paths = changed.TryGetValue(sha256, out List<string>? known) ? known : changed[sha256.ToUpperInvariant()] = [];
        if (paths.Contains(gamePath, StringComparer.OrdinalIgnoreCase))
        {
            return true;
        }
        paths.Add(gamePath);
        return WriteJson(IndexPath, changed.OrderBy(pair => pair.Key, StringComparer.Ordinal).ToDictionary(pair => pair.Key, pair => pair.Value));
    }

    // A new folder backups\mods\displaced\<stamp>; null when it cannot be made.
    public static string? BeginDisplaced(string stamp)
    {
        string folder = Path.Combine(DisplacedFolder, stamp);
        try
        {
            Directory.CreateDirectory(folder);
            return folder;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"ModBackupConnection.BeginDisplaced: could not make {folder}: {problem.Message}");
            return null;
        }
    }

    public static string DisplacedPathOf(string stamp, string gamePath) => Path.Combine([DisplacedFolder, stamp, .. gamePath.Split('/')]);

    // Sets one live file aside into a displaced folder (streamed, hashed, flushed) and rewrites its displaced.json with the entry added; the hash, or the
    // plain reason (the copy removed).
    public static (string? Sha256, string? Problem) Displace(string stamp, string liveFile, DisplacedEntry entry)
    {
        string target = DisplacedPathOf(stamp, entry.Path);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            return (null, problem.Message);
        }
        (string? hash, long size, string? copyProblem) = FileSystemConnection.WriteHashedFrom(liveFile, target);
        if (hash is null || !string.Equals(hash, entry.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            FileSystemConnection.DeleteQuietly(target);
            return (null, copyProblem ?? "the file changed while it was being set aside");
        }
        IReadOnlyList<DisplacedEntry> entries = [.. ReadDisplacedList(stamp) ?? [], entry with { Sha256 = hash, Size = size }];
        bool listed = WriteJson(Path.Combine(DisplacedFolder, stamp, DisplacedFileName), entries);
        DataFolderConnection.AppendLogLine($"ModBackupConnection.Displace: set {liveFile} aside as {target} ({entry.Reason}){(listed ? "" : "; displaced.json could NOT be written")}");
        return listed ? (hash, null) : (null, "the list of set-aside files could not be written");
    }

    // displaced.json of one stamp; null when missing or unreadable (whether its entries may be used is ModRecordRules.DisplacedProblem).
    public static IReadOnlyList<DisplacedEntry>? ReadDisplacedList(string stamp)
    {
        return JsonFileConnection.Read<List<DisplacedEntry>>(Path.Combine(DisplacedFolder, stamp, DisplacedFileName), "ModBackupConnection.ReadDisplacedList").Value;
    }

    // The stamps of the displaced folders, oldest first (stamps sort by time).
    public static IReadOnlyList<string> DisplacedStamps() => FileSystemConnection.FolderNames(DisplacedFolder).OrderBy(name => name, StringComparer.Ordinal).ToList();

    // Removes one displaced folder for good; false when it is not there or cannot be removed.
    public static bool RemoveDisplaced(string stamp)
    {
        string folder = Path.Combine(DisplacedFolder, stamp);
        try
        {
            if (!Directory.Exists(folder))
            {
                return false;
            }
            Directory.Delete(folder, recursive: true);
            DataFolderConnection.AppendLogLine($"ModBackupConnection.RemoveDisplaced: removed {folder}");
            return true;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"ModBackupConnection.RemoveDisplaced: could not remove {folder}: {problem.Message}");
            return false;
        }
    }

    // Moves a mods record file into backups\mods\records\<stamp>\ (never pruned); false when Windows refuses.
    public static bool SetAsideRecord(string recordFile, string stamp)
    {
        string folder = Path.Combine(Combined(RecordsRelative), stamp);
        try
        {
            Directory.CreateDirectory(folder);
            File.Move(recordFile, Path.Combine(folder, Path.GetFileName(recordFile)));
            DataFolderConnection.AppendLogLine($"ModBackupConnection.SetAsideRecord: moved {recordFile} to {folder}");
            return true;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"ModBackupConnection.SetAsideRecord: could not move {recordFile}: {problem.Message}");
            return false;
        }
    }

    // Free bytes on the data folder's drive; null when Windows cannot say.
    public static long? FreeBytes() => FileSystemConnection.FreeBytesAt(DataFolderConnection.Root);

    private static bool WriteJson<T>(string path, T value) => JsonFileConnection.WriteDurable(path, value, keepPrevious: false, "ModBackupConnection.WriteJson");

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by the mod actions)
}
