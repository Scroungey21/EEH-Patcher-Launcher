// FILE: launcher/Core/Shapes/DeletedProfileEntry.cs
// WHAT: One row of the Saves screen's Deleted profiles list (BUILD_PROMPT 5.3) and of profile-list's "deleted": a deleted profile's kept backup in <data folder>\backups\deleted-profiles\<profile id>\<id>\, with its name, when it was deleted and whether its files still match their record.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/SaveFingerprint.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Backup is what profile-restore and profile-purge take: "<profile id>/<id>" (one profile can be deleted, restored and deleted again, so it may have
// several). Name is the profile's name when it was deleted (from its profile.json). Deleted is the local time read from the id. Intact and Problem as
// in SaveBackupEntry; profile-restore refuses a backup that is not intact, profile-purge does not need it intact.
public sealed record DeletedProfileEntry(
    [property: JsonPropertyName("backup"), JsonPropertyOrder(1)] string Backup,
    [property: JsonPropertyName("profileId"), JsonPropertyOrder(2)] string ProfileId,
    [property: JsonPropertyName("name"), JsonPropertyOrder(3)] string? Name,
    [property: JsonPropertyName("deleted"), JsonPropertyOrder(4)] DateTime Deleted,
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
