// FILE: launcher/Core/Shapes/ModSessionCounts.cs
// WHAT: The mods part of play's summary (Phase 6): how many files Play's reconcile wrote with mod bytes and how many it put back to their original.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Left out of the summary when the launcher has no mod state (a Phase 4 Play).
public sealed record ModSessionCounts(
    [property: JsonPropertyName("applied"), JsonPropertyOrder(1)] int Applied,
    [property: JsonPropertyName("restored"), JsonPropertyOrder(2)] int Restored)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
