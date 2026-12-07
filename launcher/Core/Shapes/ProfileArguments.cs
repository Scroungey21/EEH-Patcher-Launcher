// FILE: launcher/Core/Shapes/ProfileArguments.cs
// WHAT: The --json-args of profile-switch and profile-delete: the id of the profile to switch to or to delete, as profile-list prints it.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Profile is an id, never a name or a path; a missing or empty one is INVALID_ARGUMENT, an unknown one PROFILE_NOT_FOUND. Unknown keys are refused.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ProfileArguments(
    [property: JsonPropertyName("profile")] string? ProfileId = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
