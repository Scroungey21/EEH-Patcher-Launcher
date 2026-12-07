// FILE: launcher/Core/Connections/AndroidArchiveConnection.cs
// WHAT: The APK and XAPK archives (ZIP files) of an Android import, read only (BUILD_PROMPT 5.1 sources 1-4): the entry list as the central directory declares it, the text of a small entry (manifest.json), the streamed and hashed extraction of one entry into the import folder with its CRC-32 checked (.NET does not check it on reading), and the bytes of an APK's AndroidManifest.xml. The archive is opened for reading, sharing with any writer (a size or CRC check catches a file that changes under the read), and never changed; a file another program holds locked is told apart from a damaged one.
// ROLE: Connections
// TALKS TO: launcher/Core/Shapes/ArchiveEntry.cs, launcher/Core/Shapes/TransferOutcome.cs, launcher/Core/Connections/AndroidSourceConnection.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs
// EDIT HERE: the manifest entry name and the CRC polynomial are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.IO;
using System.IO.Compression;
using System.Text;
using EEH.Core.Shapes;

namespace EEH.Core.Connections;

public static class AndroidArchiveConnection
{
    private const string ManifestEntryName = "AndroidManifest.xml";
    private const FileShare SharedRead = FileShare.ReadWrite | FileShare.Delete;
    private const uint CrcPolynomial = 0xEDB88320;
    private const char ByteOrderMark = '\uFEFF';
    private const string NotReadable = "the archive is damaged or cut short";
    private const string NoManifest = "it has no AndroidManifest.xml";
    private const string ManifestTooLarge = "its AndroidManifest.xml is larger than 4 MiB";
    private const string CrcMismatch = "the entry's CRC-32 does not match its data (the archive is damaged)";
    private const string NoEntry = "the archive has no entry {0}";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // Every entry (name exactly as stored, length, compressed length); null with the reason when the file is not a readable ZIP.
    public static (IReadOnlyList<ArchiveEntry>? Entries, string? Problem) ListEntries(string zipPath)
    {
        try
        {
            using ZipArchive archive = Open(zipPath);
            List<ArchiveEntry> entries = archive.Entries.Select(entry => new ArchiveEntry(entry.FullName, entry.Length, entry.CompressedLength)).ToList();
            DataFolderConnection.AppendLogLine($"AndroidArchiveConnection.ListEntries: {entries.Count} entries in {zipPath}");
            return (entries, null);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            DataFolderConnection.AppendLogLine($"AndroidArchiveConnection.ListEntries: could not read {zipPath}: {problem.Message}");
            return (null, AndroidSourceConnection.ReadProblemOf(problem, NotReadable));
        }
    }

    // The UTF-8 text of one entry no longer than maximumBytes; null with the reason otherwise.
    public static (string? Text, string? Problem) ReadEntryText(string zipPath, string entryName, int maximumBytes)
    {
        (byte[]? bytes, string? problem) = ReadEntryBytes(zipPath, entryName, maximumBytes, string.Format(NoEntry, entryName), $"{entryName} is larger than {maximumBytes} bytes");
        return bytes is null ? (null, problem) : (new UTF8Encoding(false).GetString(bytes).TrimStart(ByteOrderMark), null);
    }

    // The bytes of an APK's AndroidManifest.xml (at most maximumBytes); null with the reason ("<name>: <reason>" is the caller's sentence).
    public static (byte[]? Bytes, string? Problem) ReadManifestBytes(string apkPath, int maximumBytes)
    {
        return ReadEntryBytes(apkPath, ManifestEntryName, maximumBytes, NoManifest, ManifestTooLarge);
    }

    private static (byte[]? Bytes, string? Problem) ReadEntryBytes(string zipPath, string entryName, int maximumBytes, string missing, string tooLarge)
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
            DataFolderConnection.AppendLogLine($"AndroidArchiveConnection.ReadEntryBytes: could not read {entryName} of {zipPath}: {problem.Message}");
            return (null, AndroidSourceConnection.ReadProblemOf(problem, NotReadable));
        }
    }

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
                return new TransferOutcome(false, 0, null, Problem: string.Format(NoEntry, entryName));
            }
            uint[] table = CrcTable();
            uint crc = 0xFFFFFFFF;
            using Stream stream = entry.Open();
            TransferOutcome outcome = AndroidSourceConnection.TransferStream(stream, entry.Length, destination, copied, cancellation, (block, count) => crc = Update(table, crc, block, count));
            outcome = outcome.Ok && (crc ^ 0xFFFFFFFF) != entry.Crc32 ? Damaged(destination, outcome) : outcome;
            DataFolderConnection.AppendLogLine($"AndroidArchiveConnection.ExtractEntry: {entryName} of {zipPath} to {destination}: {(outcome.Ok ? $"{outcome.Size} bytes, {outcome.Sha256}" : outcome.Problem ?? "stopped")}");
            return outcome;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            DataFolderConnection.AppendLogLine($"AndroidArchiveConnection.ExtractEntry: could not read {entryName} of {zipPath}: {problem.Message}");
            return new TransferOutcome(false, 0, null, Problem: AndroidSourceConnection.ReadProblemOf(problem, NotReadable));
        }
    }

    private static TransferOutcome Damaged(string destination, TransferOutcome copied)
    {
        FileSystemConnection.DeleteQuietly(destination);
        return new TransferOutcome(false, copied.Size, null, Problem: CrcMismatch);
    }

    // The archive opened for reading with shared reading; the file stream is closed when the archive cannot be read.
    private static ZipArchive Open(string zipPath)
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
    // (none: called by launcher/Core/Actions/AndroidSourceActions.cs and launcher/Core/Actions/AndroidPhoneActions.cs)
}
