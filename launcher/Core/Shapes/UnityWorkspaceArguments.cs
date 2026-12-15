// FILE: launcher/Core/Shapes/UnityWorkspaceArguments.cs
// WHAT: The destination and Windows install or Android package inputs for a new local Unity mod workspace.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record UnityWorkspaceArguments(
    [property: JsonPropertyName("output")] string? Output = null,
    [property: JsonPropertyName("path")] string? Path = null,
    [property: JsonPropertyName("name")] string? Name = null,
    [property: JsonPropertyName("apk")] string? Apk = null,
    [property: JsonPropertyName("obb")] string? Obb = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: a record only)
}
