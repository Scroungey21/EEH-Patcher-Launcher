// FILE: launcher/Core/Shapes/RecoverArguments.cs
// WHAT: The --json-args of recover: none to only report a left-over session sentinel (never restores silently, BUILD_PROMPT 5.3), or the user's choice "keep" or "restore".
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/RecoveryChoice.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// A choice with no sentinel pending is not an error: the result says nothing was pending. Unknown keys are refused.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RecoverArguments(
    [property: JsonPropertyName("choice")] RecoveryChoice? Choice = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
