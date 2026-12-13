// FILE: launcher/Core/Connections/ModRecordConnection.cs
// WHAT: The mods record files in <data folder>\mods (Phase 6, BUILD_PROMPT 5.4, 6.5, critique C1): deployed.json (what the mods own in the game folder; written durably with the replaced file kept as deployed.json.previous, which a rebuild of a lost record reads), operation.json (the journal of a mod operation under way, written durably), live.json (remembered readings mod-list may reuse, critique L3) and the exclusive mods/operation.lock.
// ROLE: Connections
// TALKS TO: launcher/Core/Shapes/DeployedRecord.cs, launcher/Core/Shapes/ModJournal.cs, launcher/Core/Shapes/ModLiveReading.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/JsonFileConnection.cs, launcher/Core/Connections/ModStoreConnection.cs
// EDIT HERE: the file names are the constants in SETUP. A file that does not parse is reported as unreadable and never overwritten by a read; whether a record that parses may be used is launcher/Core/Rules/ModRecordRules.cs, applied by launcher/Core/Actions/ModStoreActions.cs.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.IO;
using EEH.Core.Shapes;

namespace EEH.Core.Connections;

public static class ModRecordConnection
{
    private const string RecordFileName = "deployed.json";
    private const string PreviousSuffix = ".previous";
    private const string JournalFileName = "operation.json";
    private const string LockFileName = "operation.lock";
    private const string ReadingsFileName = "live.json";
    private const string Caller = "ModRecordConnection.Read";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static string RecordPath => Path.Combine(ModStoreConnection.Folder, RecordFileName);

    public static string JournalPath => Path.Combine(ModStoreConnection.Folder, JournalFileName);

    // The exclusive mods lock (install, uninstall, apply, resolve, displaced restore and remove, record-resolve); null while another holder has it.
    public static IDisposable? LockOperation() => DataFolderConnection.HoldLockFile(Path.Combine(ModStoreConnection.Folder, LockFileName), "ModRecordConnection.LockOperation");

    // deployed.json: (record, false) when it reads, (null, false) when it is missing, (null, true) when it is there but does not parse as a record.
    public static (DeployedRecord? Record, bool Unreadable) ReadRecord() => JsonFileConnection.Read<DeployedRecord>(RecordPath, Caller);

    // deployed.json.previous (the record before the last write), as ReadRecord; read only by the rebuild of a lost record.
    public static (DeployedRecord? Record, bool Unreadable) ReadPreviousRecord() => JsonFileConnection.Read<DeployedRecord>(RecordPath + PreviousSuffix, Caller);

    // Writes deployed.json durably, keeping the file it replaces as deployed.json.previous. False when Windows refuses (logged).
    public static bool WriteRecord(DeployedRecord record) => JsonFileConnection.WriteDurable(RecordPath, record, keepPrevious: true, "ModRecordConnection.WriteRecord");

    // operation.json, as ReadRecord.
    public static (ModJournal? Journal, bool Unreadable) ReadJournal() => JsonFileConnection.Read<ModJournal>(JournalPath, Caller);

    public static bool WriteJournal(ModJournal journal) => JsonFileConnection.WriteDurable(JournalPath, journal, keepPrevious: false, "ModRecordConnection.WriteJournal");

    // Removes operation.json (true when it is gone).
    public static bool DeleteJournal()
    {
        bool gone = FileSystemConnection.DeleteQuietly(JournalPath) && !File.Exists(JournalPath);
        DataFolderConnection.AppendLogLine($"ModRecordConnection.DeleteJournal: {(gone ? "removed" : "could NOT remove")} {JournalPath}");
        return gone;
    }

    // live.json: the remembered readings (empty when missing or unreadable; it is only a hint).
    public static IReadOnlyList<ModLiveReading> ReadReadings() => JsonFileConnection.Read<List<ModLiveReading>>(Path.Combine(ModStoreConnection.Folder, ReadingsFileName), Caller).Value ?? [];

    public static void WriteReadings(IReadOnlyList<ModLiveReading> readings) =>
        JsonFileConnection.WriteDurable(Path.Combine(ModStoreConnection.Folder, ReadingsFileName), readings, keepPrevious: false, "ModRecordConnection.WriteReadings");

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by the mod actions)
}
