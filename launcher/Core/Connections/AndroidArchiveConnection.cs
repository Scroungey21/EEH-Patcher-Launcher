// FILE: launcher/Core/Connections/AndroidArchiveConnection.cs
// WHAT: The APK and XAPK archives (ZIP files) of an Android import, read only (BUILD_PROMPT 5.1 sources 1-4): the entry list as the central directory declares it, the text of a small entry (manifest.json), the streamed and hashed extraction of one entry into the import folder with its CRC-32 checked, and the manifest and native library header prefixes of an APK. The ZIP reading itself is launcher/Core/Connections/ZipArchiveConnection.cs (Phase 6 generalised it); this file keeps the Android names and sentences.
// ROLE: Connections
// TALKS TO: launcher/Core/Shapes/ArchiveEntry.cs, launcher/Core/Shapes/TransferOutcome.cs, launcher/Core/Connections/ZipArchiveConnection.cs, launcher/Core/Connections/AndroidSourceConnection.cs
// EDIT HERE: the manifest entry name and the Android sentences are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.IO;
using System.IO.Compression;
using System.Text;
using EEH.Core.Shapes;

namespace EEH.Core.Connections;

public static class AndroidArchiveConnection
{
    private const string ManifestEntryName = "AndroidManifest.xml";
    private const char ByteOrderMark = '\uFEFF';
    private const string NoManifest = "it has no AndroidManifest.xml";
    private const string ManifestTooLarge = "its AndroidManifest.xml is larger than 4 MiB";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // Every entry (name exactly as stored, length, compressed length); null with the reason when the file is not a readable ZIP.
    public static (IReadOnlyList<ArchiveEntry>? Entries, string? Problem) ListEntries(string zipPath) => ZipArchiveConnection.ListEntries(zipPath);

    // Bounded prefixes only. An unreadable entry remains in the result with an empty prefix.
    internal static (IReadOnlyList<(string Abi, byte[] Header)>? Headers, string? Problem) ReadNativeLibraryHeaders(
        string apkPath, Func<string, string?> identifyAbi, int headerBytes)
    {
        try
        {
            using ZipArchive archive = ZipArchiveConnection.Open(apkPath);
            var headers = new List<(string Abi, byte[] Header)>();
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                if (identifyAbi(entry.FullName) is { } abi) headers.Add((abi, ReadHeader(entry, headerBytes)));
            }

            return (headers, null);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return (null, AndroidSourceConnection.ReadProblemOf(problem, ZipArchiveConnection.NotReadable));
        }
    }

    private static byte[] ReadHeader(ZipArchiveEntry entry, int headerBytes)
    {
        if (entry.IsEncrypted) return [];

        try
        {
            using Stream library = entry.Open();
            byte[] header = new byte[headerBytes];
            int length = library.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);
            return length == header.Length ? header : header[..length];
        }
        catch (Exception problem) when (problem is IOException or InvalidDataException)
        {
            return [];
        }
    }

    // The UTF-8 text of one entry no longer than maximumBytes; null with the reason otherwise.
    public static (string? Text, string? Problem) ReadEntryText(string zipPath, string entryName, int maximumBytes)
    {
        (byte[]? bytes, string? problem) = ZipArchiveConnection.ReadEntryBytes(zipPath, entryName, maximumBytes, ZipArchiveConnection.NoEntryProblem(entryName), $"{entryName} is larger than {maximumBytes} bytes");
        return bytes is null ? (null, problem) : (new UTF8Encoding(false).GetString(bytes).TrimStart(ByteOrderMark), null);
    }

    // The bytes of an APK's AndroidManifest.xml (at most maximumBytes); null with the reason ("<name>: <reason>" is the caller's sentence).
    public static (byte[]? Bytes, string? Problem) ReadManifestBytes(string apkPath, int maximumBytes)
    {
        return ZipArchiveConnection.ReadEntryBytes(apkPath, ManifestEntryName, maximumBytes, NoManifest, ManifestTooLarge);
    }

    // Streams one entry into destination (which must not exist), hashing it and checking the CRC-32 the archive declares; a damaged entry leaves no file.
    public static TransferOutcome ExtractEntry(string zipPath, string entryName, string destination, Action<long>? copied, CancellationToken cancellation)
    {
        return ZipArchiveConnection.ExtractEntry(zipPath, entryName, destination, copied, cancellation);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (called by launcher/Core/Actions/AndroidSourceActions.cs, launcher/Core/Actions/AndroidPhoneActions.cs and launcher/Core/Actions/AndroidCompatibilityActions.cs)
}
