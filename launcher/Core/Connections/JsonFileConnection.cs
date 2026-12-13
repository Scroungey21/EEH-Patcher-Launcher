// FILE: launcher/Core/Connections/JsonFileConnection.cs
// WHAT: The one JSON read and write of the launcher's own small JSON files in the data folder (Phase 6 fix stage, review finding 8): a file read with shared reading and parsed into a record, told apart as missing, readable or there-but-unreadable (logged), and a record written indented, durably (flushed to disk, then moved into place, optionally keeping the replaced file as <name>.previous). The mods record, journal and readings, the originals index and displaced lists, the mod store's installed.json and store.json, and the repository caches go through it.
// ROLE: Connections
// TALKS TO: launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/DataFolderConnection.cs
// EDIT HERE: the one serializer setting (indented) is in SETUP. A file that does not parse is reported, never overwritten by a read.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.IO;
using System.Text.Json;

namespace EEH.Core.Connections;

public static class JsonFileConnection
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (value, false) when the file reads as T; (null, false) when it is missing; (null, true) when it is there but cannot be read or parsed (logged
    // with the caller's name). The record's own strictness (unknown keys) applies.
    public static (T? Value, bool Unreadable) Read<T>(string path, string caller) where T : class
    {
        if (!File.Exists(path))
        {
            return (null, false);
        }
        string? text = FileSystemConnection.ReadSharedText(path);
        try
        {
            T? value = text is null ? null : JsonSerializer.Deserialize<T>(text);
            return value is null ? (null, true) : (value, false);
        }
        catch (JsonException problem)
        {
            DataFolderConnection.AppendLogLine($"{caller}: {path} does not read: {problem.Message}");
            return (null, true);
        }
    }

    // The indented UTF-8 bytes of a record (for a caller that writes them its own way).
    public static byte[] BytesOf<T>(T value) => JsonSerializer.SerializeToUtf8Bytes(value, Indented);

    // Writes a record durably (FileSystemConnection.WriteBytesDurable); false when Windows refuses (logged with the caller's name).
    public static bool WriteDurable<T>(string path, T value, bool keepPrevious, string caller)
    {
        try
        {
            FileSystemConnection.WriteBytesDurable(path, BytesOf(value), keepPrevious);
            return true;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"{caller}: could not write {path}: {problem.Message}");
            return false;
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Connections/ModRecordConnection.cs, ModBackupConnection.cs, ModStoreConnection.cs and RepositoryStoreConnection.cs)
}
