// FILE: launcher/Core/Shapes/ActiveProfileRecord.cs
// WHAT: The record <data folder>\profiles\active.json: which profile's save is the live save now, and when that last changed (adoption, a finished switch, a recovery).
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Written only after a switch has written and checked the target's save, so a crash mid-switch leaves it naming the profile the sentinel's backup
// belongs to. Unknown keys are refused on reading.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ActiveProfileRecord(
    [property: JsonPropertyName("profile"), JsonPropertyOrder(1)] string ProfileId,
    [property: JsonPropertyName("changedUtc"), JsonPropertyOrder(2)] DateTimeOffset ChangedUtc)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
