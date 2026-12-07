// FILE: launcher/Core/Shapes/DeletedProfileArguments.cs
// WHAT: The --json-args of profile-restore (bring a deleted profile back) and profile-purge (remove a deleted profile's kept backup for good): the backup as profile-list prints it, "<profile id>/<id>".
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Backup is never a path; anything that is not an existing backups\deleted-profiles\<profile id>\<id> is BACKUP_NOT_FOUND, a missing or empty one
// INVALID_ARGUMENT. Unknown keys are refused.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DeletedProfileArguments(
    [property: JsonPropertyName("backup")] string? Backup = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
