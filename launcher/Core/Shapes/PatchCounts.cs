// FILE: launcher/Core/Shapes/PatchCounts.cs
// WHAT: Patch counts from the patcher's report (patch_report.json "patches"[].status): total, applied, no-op and failed.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

public sealed record PatchCounts(
    [property: JsonPropertyName("total"), JsonPropertyOrder(1)] int Total,
    [property: JsonPropertyName("applied"), JsonPropertyOrder(2)] int Applied,
    [property: JsonPropertyName("noOp"), JsonPropertyOrder(3)] int NoOp,
    [property: JsonPropertyName("failed"), JsonPropertyOrder(4)] int Failed)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
