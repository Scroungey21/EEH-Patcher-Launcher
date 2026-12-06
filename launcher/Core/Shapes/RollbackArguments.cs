// FILE: launcher/Core/Shapes/RollbackArguments.cs
// WHAT: The --json-args of rollback: an optional game folder and the id of the backup to put back, as list-backups prints it.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Backup is an id, never a path: a launcher backup (yyyyMMdd_HHmmss[_n]) or a deploy backup (live_yyyyMMdd_HHmmss) of this install; anything else
// is BACKUP_NOT_FOUND. restoration/tools/deploy.py --rollback passes an id as it is, and a folder only when list-backups shows it for this install (as that backup's id). Unknown keys are refused.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RollbackArguments(
    [property: JsonPropertyName("path")] string? Path = null,
    [property: JsonPropertyName("backup")] string? Backup = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
