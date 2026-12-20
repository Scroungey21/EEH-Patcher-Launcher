// FILE: launcher/Core/Shapes/AndroidTexturePackageArguments.cs
// WHAT: A local Android Unity workspace and the new texture mod ZIP's identity and destination.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AndroidTexturePackageArguments(
    [property: JsonPropertyName("workspace")] string? Workspace = null,
    [property: JsonPropertyName("output")] string? Output = null,
    [property: JsonPropertyName("id")] string? Id = null,
    [property: JsonPropertyName("name")] string? Name = null,
    [property: JsonPropertyName("version")] string? Version = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none)

    // ===== 3. RUN: what executes when this file is used =====
    // (none)
}
