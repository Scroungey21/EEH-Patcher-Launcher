// FILE: launcher/Core/Shapes/ModInstallArguments.cs
// WHAT: The --json-args of mod-install (Phase 6): the mod ZIP, and replace to overwrite the same or an older version with other bytes.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Unknown keys are refused (INVALID_ARGUMENT). Without replace the same version with other files is MOD_VERSION_EXISTS.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ModInstallArguments(
    [property: JsonPropertyName("zip")] string? Zip = null,
    [property: JsonPropertyName("replace")] bool Replace = false)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
