// FILE: launcher/Core/Shapes/SaveBackupManifest.cs
// WHAT: The backup.json record inside every launcher save backup (<data folder>\backups\saves\<profile id>\<id>\ and backups\deleted-profiles\<profile id>\<id>\) and stored profile slot (profiles\<id>\save\): when, why, whose, from which key, the save's fingerprint and every file with its hash, so the backup can be checked before it is used.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/SaveBackupReason.cs, launcher/Core/Shapes/SaveFingerprint.cs, launcher/Core/Shapes/SaveFile.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Id is the folder name, yyyyMMdd_HHmmss[_n] local time (BackupRules.NewId, the same form as the game-file backups); a stored slot uses the id of the
// moment it was written. ProfileName is set only for a deleted profile's backup (Reason ProfileDeleted). SaveKey and SaveFolder are the save location
// the save was exported from (a copy of another backup keeps its source's): an import always goes to the configured location, and a backup from
// another location is listed as not intact and never written into this one (SaveBackupRules.ManifestProblem). SaveFolder is null in backups written
// before the Phase 3 fix stage. Files lists every file in the folder except backup.json, ordinal by path. Harness exports to an explicit folder carry
// no backup.json (they keep the exact SaveGuard layout). Unknown keys are refused on reading; missing ones read as null.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SaveBackupManifest(
    [property: JsonPropertyName("id"), JsonPropertyOrder(1)] string Id,
    [property: JsonPropertyName("profileId"), JsonPropertyOrder(2)] string ProfileId,
    [property: JsonPropertyName("profileName"), JsonPropertyOrder(3)] string? ProfileName,
    [property: JsonPropertyName("createdUtc"), JsonPropertyOrder(4)] DateTimeOffset CreatedUtc,
    [property: JsonPropertyName("reason"), JsonPropertyOrder(5)] SaveBackupReason Reason,
    [property: JsonPropertyName("saveKey"), JsonPropertyOrder(6)] string SaveKey,
    [property: JsonPropertyName("fingerprint"), JsonPropertyOrder(7)] SaveFingerprint Fingerprint,
    [property: JsonPropertyName("files"), JsonPropertyOrder(8)] IReadOnlyList<SaveFile> Files,
    [property: JsonPropertyName("saveFolder"), JsonPropertyOrder(9), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SaveFolder = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
