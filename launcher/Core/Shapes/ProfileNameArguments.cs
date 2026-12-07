// FILE: launcher/Core/Shapes/ProfileNameArguments.cs
// WHAT: The --json-args of profile-create (an optional name), profile-rename (a profile id and its new name) and profile-duplicate (a profile id and an optional name for the duplicate).
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Name absent: create takes "Profile N" and duplicate "<name> (2)" (ProfileRules). Name present: trimmed, then checked (PROFILE_NAME_INVALID,
// PROFILE_NAME_TAKEN). profile-create refuses a profile id (INVALID_ARGUMENT); rename needs both. Unknown keys are refused.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ProfileNameArguments(
    [property: JsonPropertyName("profile")] string? ProfileId = null,
    [property: JsonPropertyName("name")] string? Name = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
