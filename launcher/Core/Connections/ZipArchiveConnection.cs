// FILE: launcher/Core/Connections/ZipArchiveConnection.cs
// WHAT: Any ZIP archive the launcher reads (Phase 6, generalised from the Phase 9a Android import): the entry list as the central directory declares it (encrypted entries marked), the bytes of one small entry, and the streamed and hashed extraction of one entry with its CRC-32 checked (.NET does not check it on reading). The archive is opened for reading, sharing with any writer (a size or CRC check catches a file that changes under the read), and never changed; a file another program holds locked is told apart from a damaged one.
// ROLE: Connections
// TALKS TO: launcher/Core/Shapes/ArchiveEntry.cs, launcher/Core/Shapes/TransferOutcome.cs, launcher/Core/Connections/AndroidSourceConnection.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs
// EDIT HERE: the CRC polynomial and the sentences are the constants in SETUP; the APK and XAPK reading keeps its own names in launcher/Core/Connections/AndroidArchiveConnection.cs, which calls this file.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.IO;
using System.IO.Compression;
using EEH.Core.Shapes;

namespace EEH.Core.Connections;

public static class ZipArchiveConnection
{
    public const string NotReadable = "the archive is damaged or cut short";
    private const FileShare SharedRead = FileShare.ReadWrite | FileShare.Delete;
    private const uint CrcPolynomial = 0xEDB88320;
    private const string CrcMismatch = "the entry's CRC-32 does not match its data (the archive is damaged)";
    private const string NoEntry = "the archive has no entry {0}";
    private static readonly uint[] EntryCrcTable = CrcTable();

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // Every entry (name exactly as stored, length, compressed length, encrypted); null with the reason when the file is not a readable ZIP.
    public static (IReadOnlyList<ArchiveEntry>? Entries, string? Problem) ListEntries(string zipPath)
    {
        try
        {
            using ZipArchive archive = Open(zipPath);
            List<ArchiveEntry> entries = archive.Entries.Select(entry => new ArchiveEntry(entry.FullName, entry.Length, entry.CompressedLength, entry.IsEncrypted)).ToList();
            DataFolderConnection.AppendLogLine($"ZipArchiveConnection.ListEntries: {entries.Count} entries in {zipPath}");
            return (entries, null);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            DataFolderConnection.AppendLogLine($"ZipArchiveConnection.ListEntries: could not read {zipPath}: {problem.Message}");
            return (null, AndroidSourceConnection.ReadProblemOf(problem, NotReadable));
        }
    }

    // The bytes of one entry no longer than maximumBytes; null with the reason (missing and tooLarge are the caller's sentences).
    public static (byte[]? Bytes, string? Problem) ReadEntryBytes(string zipPath, string entryName, int maximumBytes, string missing, string tooLarge)
    {
        try
        {
            using ZipArchive archive = Open(zipPath);
            ZipArchiveEntry? entry = archive.Entries.FirstOrDefault(item => item.FullName == entryName);
            if (entry is null || entry.Length > maximumBytes)
            {
                return (null, entry is null ? missing : tooLarge);
            }
            using Stream stream = entry.Open();
            byte[] bytes = new byte[entry.Length];
            int read = stream.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false);
            return read == bytes.Length ? (bytes, null) : (null, NotReadable);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            DataFolderConnection.AppendLogLine($"ZipArchiveConnection.ReadEntryBytes: could not read {entryName} of {zipPath}: {problem.Message}");
            return (null, AndroidSourceConnection.ReadProblemOf(problem, NotReadable));
        }
    }

    // The archive's path made absolute (null for an unusable path), whether it is a file, and its bare name (what results and records may show).
    public static string? FullPathOf(string path)
    {
        try
        {
            return Path.GetFullPath(path.Trim());
        }
        catch (Exception problem) when (problem is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    public static bool IsFile(string path) => File.Exists(path);

    public static string FileNameOf(string path) => Path.GetFileName(path);

    // The sentence of a missing entry, for callers that name it.
    public static string NoEntryProblem(string entryName) => string.Format(NoEntry, entryName);

    // Streams one entry into destination (which must not exist) through AndroidSourceConnection.TransferStream, then checks the CRC-32 the archive declares;
    // a damaged entry leaves no file.
    public static TransferOutcome ExtractEntry(string zipPath, string entryName, string destination, Action<long>? copied, CancellationToken cancellation)
    {
        try
        {
            using ZipArchive archive = Open(zipPath);
            ZipArchiveEntry? entry = archive.Entries.FirstOrDefault(item => item.FullName == entryName);
            if (entry is null)
            {
                return new TransferOutcome(false, 0, null, Problem: NoEntryProblem(entryName));
            }
            uint crc = 0xFFFFFFFF;
            using Stream stream = entry.Open();
            TransferOutcome outcome = AndroidSourceConnection.TransferStream(stream, entry.Length, destination, copied, cancellation, (block, count) => crc = Update(EntryCrcTable, crc, block, count));
            outcome = outcome.Ok && (crc ^ 0xFFFFFFFF) != entry.Crc32 ? Damaged(destination, outcome) : outcome;
            DataFolderConnection.AppendLogLine($"ZipArchiveConnection.ExtractEntry: {entryName} of {zipPath} to {destination}: {(outcome.Ok ? $"{outcome.Size} bytes, {outcome.Sha256}" : outcome.Problem ?? "stopped")}");
            return outcome;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            DataFolderConnection.AppendLogLine($"ZipArchiveConnection.ExtractEntry: could not read {entryName} of {zipPath}: {problem.Message}");
            return new TransferOutcome(false, 0, null, Problem: AndroidSourceConnection.ReadProblemOf(problem, NotReadable));
        }
    }

    private static TransferOutcome Damaged(string destination, TransferOutcome copied)
    {
        FileSystemConnection.DeleteQuietly(destination);
        return new TransferOutcome(false, copied.Size, null, Problem: CrcMismatch);
    }

    internal static void CopyCheckedEntry(ZipArchiveEntry entry, Stream output, byte[] buffer, CancellationToken cancellation)
    {
        using Stream source = entry.Open();
        long remaining = entry.Length;
        uint crc = 0xFFFFFFFF;
        while (remaining > 0)
        {
            cancellation.ThrowIfCancellationRequested();
            int count = source.Read(buffer, 0, (int)Math.Min(remaining, buffer.Length));
            if (count == 0)
            {
                throw new InvalidDataException($"The archive entry {entry.FullName} ended early.");
            }
            output.Write(buffer, 0, count);
            crc = Update(EntryCrcTable, crc, buffer, count);
            remaining -= count;
        }
        if (source.ReadByte() != -1 || (crc ^ 0xFFFFFFFF) != entry.Crc32)
        {
            throw new InvalidDataException($"The archive entry {entry.FullName} failed its size or CRC check.");
        }
    }

    // The archive opened for reading with shared reading; the file stream is closed when the archive cannot be read.
    internal static ZipArchive Open(string zipPath)
    {
        var stream = new FileStream(zipPath, FileMode.Open, FileAccess.Read, SharedRead);
        try
        {
            return new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: false);
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    private static uint[] CrcTable()
    {
        var table = new uint[256];
        for (uint index = 0; index < 256; index++)
        {
            uint value = index;
            for (int bit = 0; bit < 8; bit++)
            {
                value = (value & 1) != 0 ? CrcPolynomial ^ (value >> 1) : value >> 1;
            }
            table[index] = value;
        }
        return table;
    }

    private static uint Update(uint[] table, uint crc, byte[] block, int count)
    {
        for (int index = 0; index < count; index++)
        {
            crc = table[(crc ^ block[index]) & 0xFF] ^ (crc >> 8);
        }
        return crc;
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Connections/AndroidArchiveConnection.cs and launcher/Core/Actions/ModsActions.cs)
}
