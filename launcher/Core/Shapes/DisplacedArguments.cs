// FILE: launcher/Core/Shapes/DisplacedArguments.cs
// WHAT: The --json-args of mod-displaced-restore and mod-displaced-remove (Phase 6, critique M2): the game folder (restore only; else detected) and the set-aside folder's stamp.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Unknown keys are refused (INVALID_ARGUMENT).
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DisplacedArguments(
    [property: JsonPropertyName("path")] string? Path = null,
    [property: JsonPropertyName("stamp")] string? Stamp = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
