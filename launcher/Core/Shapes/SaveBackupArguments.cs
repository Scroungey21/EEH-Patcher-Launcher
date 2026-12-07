// FILE: launcher/Core/Shapes/SaveBackupArguments.cs
// WHAT: The --json-args of save-backup: none for "Back up now" (a checked backup of the live save into the active profile's backups), or an explicit folder to export the live save into in the exact SaveGuard layout (restoration/tools/eeh/saveguard.py export_save).
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Folder: must not exist or must be empty; it gets save_registry.reg (only when the key exists), persistent\ (only when the LocalLow folder exists:
// everything in it except entries named Logs) and had_key.txt ("1" or "0", no newline), and no backup.json. Unknown keys are refused.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SaveBackupArguments(
    [property: JsonPropertyName("folder")] string? Folder = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
