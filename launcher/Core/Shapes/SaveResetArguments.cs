// FILE: launcher/Core/Shapes/SaveResetArguments.cs
// WHAT: The --json-args of save-reset: optionally an explicit folder that also receives the save as it was before the reset, in the exact SaveGuard layout (restoration/tools/eeh/saveguard.py reset_save(backup)). The checked data-folder backup is always written too.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Folder: as SaveBackupArguments.Folder (must not exist or be empty). Unknown keys are refused.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SaveResetArguments(
    [property: JsonPropertyName("folder")] string? Folder = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
