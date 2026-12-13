// FILE: launcher/Core/Shapes/ModApplyArguments.cs
// WHAT: The --json-args of mod-apply (Phase 6, BUILD_PROMPT 5.4 Apply now): the game folder (else detected) and revertAll to put every file the mods own back to its original whatever the profile enables.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Unknown keys are refused (INVALID_ARGUMENT).
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ModApplyArguments(
    [property: JsonPropertyName("path")] string? Path = null,
    [property: JsonPropertyName("revertAll")] bool RevertAll = false)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
