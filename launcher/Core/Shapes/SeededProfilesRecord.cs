// FILE: launcher/Core/Shapes/SeededProfilesRecord.cs
// WHAT: The record <data folder>\profiles\seeded.json (Phase 5): when the bundled Faithful profile was seeded, so a user who deletes or renames it never gets it back.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Faithful is the time the seed step decided (the profile written, or a profile named "Faithful" already there); null or no file means not yet. Not a
// Profile field, so profile.json keeps its shape. Unknown keys are refused on reading (a file that does not read counts as seeded: never seed twice).
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SeededProfilesRecord(
    [property: JsonPropertyName("faithful"), JsonPropertyOrder(1)] DateTimeOffset? Faithful)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
