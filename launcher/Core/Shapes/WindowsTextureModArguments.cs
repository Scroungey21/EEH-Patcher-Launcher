// FILE: launcher/Core/Shapes/WindowsTextureModArguments.cs
// WHAT: A local Windows export workspace and the identity of the texture mod to prepare and install.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WindowsTextureModArguments(
    [property: JsonPropertyName("workspace")] string? Workspace = null,
    [property: JsonPropertyName("path")] string? Path = null,
    [property: JsonPropertyName("id")] string? Id = null,
    [property: JsonPropertyName("name")] string? Name = null,
    [property: JsonPropertyName("version")] string? Version = null,
    [property: JsonPropertyName("replace")] bool Replace = false)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none)

    // ===== 3. RUN: what executes when this file is used =====
    // (none)
}
