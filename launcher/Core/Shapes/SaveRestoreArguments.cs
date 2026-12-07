// FILE: launcher/Core/Shapes/SaveRestoreArguments.cs
// WHAT: The --json-args of save-restore: exactly one of a backup id of the active profile (as save-list prints it) or a folder in the SaveGuard layout (a SaveGuard run folder, restoration/fixtures/returning_l14, an older export).
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Backup: an id under backups\saves\<active profile>\ (anything else is BACKUP_NOT_FOUND). Folder: a SaveGuard-layout folder, with or without backup.json;
// a folder that does not exist or holds none of save_registry.reg, persistent\ and had_key.txt is SAVE_NOT_FOUND (the harness turns a missing folder
// into save-reset itself). Both or neither is INVALID_ARGUMENT. Unknown keys are refused.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SaveRestoreArguments(
    [property: JsonPropertyName("backup")] string? Backup = null,
    [property: JsonPropertyName("folder")] string? Folder = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
