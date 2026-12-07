// FILE: launcher/Core/Connections/AndroidFolderConnection.cs
// WHAT: The data folder's android\ folder (BUILD_PROMPT 5.1 Android, 7.6): android\apk.json, the record of the APK file the user chose (read; written through .writing and a move so a crash never leaves half a file). The APK itself is never opened, copied or changed here.
// ROLE: Connections
// TALKS TO: launcher/Core/Shapes/ApkRecord.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs
// EDIT HERE: the folder and file names are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.IO;
using System.Text.Json;
using EEH.Core.Shapes;

namespace EEH.Core.Connections;

public static class AndroidFolderConnection
{
    private const string FolderName = "android";
    private const string RecordFileName = "apk.json";
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static string RecordPath => Path.Combine(DataFolderConnection.Root, FolderName, RecordFileName);

    // The recorded APK, or null when none is recorded or the record cannot be read (logged).
    public static ApkRecord? ReadRecord()
    {
        string? text = FileSystemConnection.ReadSharedText(RecordPath);
        try
        {
            return text is null ? null : JsonSerializer.Deserialize<ApkRecord>(text);
        }
        catch (JsonException problem)
        {
            DataFolderConnection.AppendLogLine($"AndroidFolderConnection.ReadRecord: could not read {RecordPath}: {problem.Message}");
            return null;
        }
    }

    // Writes apk.json (a newer choice replaces the older record); false when it could not be written.
    public static bool WriteRecord(ApkRecord record)
    {
        try
        {
            FileSystemConnection.WriteTextAtomic(RecordPath, JsonSerializer.Serialize(record, Indented));
            DataFolderConnection.AppendLogLine($"AndroidFolderConnection.WriteRecord: {record.Path} ({record.Sha256}, {record.Size} bytes)");
            return true;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"AndroidFolderConnection.WriteRecord: could not write {RecordPath}: {problem.Message}");
            return false;
        }
    }

    // The full path of a chosen file as Windows resolves it (relative paths against the current folder), or null for a path Windows refuses.
    public static string? FullPathOf(string file)
    {
        try
        {
            return Path.GetFullPath(file.Trim());
        }
        catch (Exception problem) when (problem is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/AndroidActions.cs)
}
