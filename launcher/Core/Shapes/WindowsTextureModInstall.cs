// FILE: launcher/Core/Shapes/WindowsTextureModInstall.cs
// WHAT: The identity and counts of a Windows texture mod prepared from local indexed edits and installed in the mod store.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

public sealed record WindowsTextureModInstall(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("version")] string Version,
    [property: JsonPropertyName("textureCount")] int TextureCount,
    [property: JsonPropertyName("containerCount")] int ContainerCount)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none)

    // ===== 3. RUN: what executes when this file is used =====
    // (none)
}
