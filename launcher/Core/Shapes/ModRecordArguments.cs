// FILE: launcher/Core/Shapes/ModRecordArguments.cs
// WHAT: The --json-args of mod-record-resolve (Phase 6, critique C2): the game folder (else detected) and the choice.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/ModRecordChoice.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Unknown keys are refused (INVALID_ARGUMENT).
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ModRecordArguments(
    [property: JsonPropertyName("path")] string? Path = null,
    [property: JsonPropertyName("choice")] ModRecordChoice? Choice = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
