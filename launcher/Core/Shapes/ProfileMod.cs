// FILE: launcher/Core/Shapes/ProfileMod.cs
// WHAT: One entry of a profile's mod set (BUILD_PROMPT 7.3 "mods": [{"id","enabled"}]); the list order is the load order. Empty until Phase 6.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ProfileMod(
    [property: JsonPropertyName("id"), JsonPropertyOrder(1)] string Id,
    [property: JsonPropertyName("enabled"), JsonPropertyOrder(2)] bool Enabled)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
