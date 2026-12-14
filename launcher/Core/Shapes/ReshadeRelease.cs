// FILE: launcher/Core/Shapes/ReshadeRelease.cs
// WHAT: The newest ReShade the launcher found (2026-12-13), kept in <data folder>\reshade\latest.json: the version read from the reshade.me page, the commit of the crosire/reshade-shaders "slim" branch, and when they were read, so the daily check runs at most once a day and the screen can say "ReShade x.y.z is available" without the network.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Version is "major.minor.patch" (launcher/Core/Rules/ReshadeReleaseRules.cs VersionOfPage); ShadersCommit is 40 lower-case hex. Unknown keys are refused.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReshadeRelease(
    [property: JsonPropertyName("version"), JsonPropertyOrder(1)] string Version,
    [property: JsonPropertyName("shadersCommit"), JsonPropertyOrder(2)] string ShadersCommit,
    [property: JsonPropertyName("checkedUtc"), JsonPropertyOrder(3)] DateTimeOffset CheckedUtc)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
