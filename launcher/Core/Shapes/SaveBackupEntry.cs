// FILE: launcher/Core/Shapes/SaveBackupEntry.cs
// WHAT: One row of save-list and of the Saves screen's Backups list: a save backup of one profile, newest first, with when and why it was taken, its fingerprint and whether its files still match its record.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/SaveBackupReason.cs, launcher/Core/Shapes/SaveFingerprint.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Id is what save-restore takes. Created is the local time read from the id. Folder is the full path, shown and opened only. Intact is false when
// backup.json cannot be read or a file no longer matches it; Problem then says why in one sentence (null when intact). A backup that is not intact is
// listed (so the user sees it) but save-restore refuses it with BACKUP_DAMAGED. Fingerprint is null when backup.json cannot be read.
public sealed record SaveBackupEntry(
    [property: JsonPropertyName("id"), JsonPropertyOrder(1)] string Id,
    [property: JsonPropertyName("profileId"), JsonPropertyOrder(2)] string ProfileId,
    [property: JsonPropertyName("created"), JsonPropertyOrder(3)] DateTime Created,
    [property: JsonPropertyName("reason"), JsonPropertyOrder(4)] SaveBackupReason? Reason,
    [property: JsonPropertyName("folder"), JsonPropertyOrder(5)] string Folder,
    [property: JsonPropertyName("fingerprint"), JsonPropertyOrder(6)] SaveFingerprint? Fingerprint,
    [property: JsonPropertyName("intact"), JsonPropertyOrder(7)] bool Intact,
    [property: JsonPropertyName("problem"), JsonPropertyOrder(8)] string? Problem)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
