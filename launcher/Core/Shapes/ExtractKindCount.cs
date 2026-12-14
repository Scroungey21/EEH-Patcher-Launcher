// FILE: launcher/Core/Shapes/ExtractKindCount.cs
// WHAT: What extract did with the objects of one kind: files written, objects skipped (an existing file under the "skip" policy, or an empty object), files kept (changed since the launcher wrote them, under "replace") and objects that failed.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

public sealed record ExtractKindCount(
    [property: JsonPropertyName("written")] int Written,
    [property: JsonPropertyName("skipped")] int Skipped,
    [property: JsonPropertyName("kept")] int Kept,
    [property: JsonPropertyName("failed")] int Failed)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
