// FILE: launcher/Core/Shapes/DeployedOwner.cs
// WHAT: The mod that owns a deployed game file in mods/deployed.json (BUILD_PROMPT 5.4): its id and the installed version whose bytes were written.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Also names a mod version in the store (the plan's target and the bytes a rollback can take back). Unknown keys are refused on reading.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DeployedOwner(
    [property: JsonPropertyName("id"), JsonPropertyOrder(1)] string Id,
    [property: JsonPropertyName("version"), JsonPropertyOrder(2)] string Version)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
