// FILE: launcher/Core/Shapes/RemovePatchArguments.cs
// WHAT: The --json-args of remove-patch (Phase 2, changed in Phase 6): the game folder (else detected) and revertMods to put every file the mods own back first.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Unknown keys are refused (INVALID_ARGUMENT). With revertMods a failure of the revert leaves the patch untouched.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RemovePatchArguments(
    [property: JsonPropertyName("path")] string? Path = null,
    [property: JsonPropertyName("revertMods")] bool RevertMods = false)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
