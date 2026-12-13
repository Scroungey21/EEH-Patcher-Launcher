// FILE: launcher/Core/Connections/AndroidArchiveConnection.cs
// WHAT: The APK and XAPK archives (ZIP files) of an Android import, read only (BUILD_PROMPT 5.1 sources 1-4): the entry list as the central directory declares it, the text of a small entry (manifest.json), the streamed and hashed extraction of one entry into the import folder with its CRC-32 checked, and the bytes of an APK's AndroidManifest.xml. The ZIP reading itself is launcher/Core/Connections/ZipArchiveConnection.cs (Phase 6 generalised it); this file keeps the Android names and sentences.
// ROLE: Connections
// TALKS TO: launcher/Core/Shapes/ArchiveEntry.cs, launcher/Core/Shapes/TransferOutcome.cs, launcher/Core/Connections/ZipArchiveConnection.cs
// EDIT HERE: the manifest entry name and the Android sentences are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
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
    // (none: called by launcher/Core/Actions/AndroidSourceActions.cs and launcher/Core/Actions/AndroidPhoneActions.cs)
}
