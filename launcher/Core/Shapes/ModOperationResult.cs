// FILE: launcher/Core/Shapes/ModOperationResult.cs
// WHAT: What one reconcile did (Phase 6, the "operation" of mod-apply's result): files deployed, redeployed, restored to their original, removed (added files), unchanged, the damaged paths skipped, the originals that differ from the baseline, and whether the folder now matches the desired mods.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Complete is false when a damaged path was skipped (BUILD_PROMPT 5.4 "stops for that file"). OriginalsDiffering is information only: originals
// the launcher put back that are not the baseline's bytes (a texture swap that was live before the mods).
public sealed record ModOperationResult(
    [property: JsonPropertyName("deployed"), JsonPropertyOrder(1)] int Deployed,
    [property: JsonPropertyName("redeployed"), JsonPropertyOrder(2)] int Redeployed,
    [property: JsonPropertyName("restored"), JsonPropertyOrder(3)] int Restored,
    [property: JsonPropertyName("removed"), JsonPropertyOrder(4)] int Removed,
    [property: JsonPropertyName("unchanged"), JsonPropertyOrder(5)] int Unchanged,
    [property: JsonPropertyName("damaged"), JsonPropertyOrder(6)] IReadOnlyList<string> Damaged,
    [property: JsonPropertyName("originalsDiffering"), JsonPropertyOrder(7)] IReadOnlyList<string> OriginalsDiffering,
    [property: JsonPropertyName("complete"), JsonPropertyOrder(8)] bool Complete)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
