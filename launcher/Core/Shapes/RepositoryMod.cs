// FILE: launcher/Core/Shapes/RepositoryMod.cs
// WHAT: One mod a repository index lists (BUILD_PROMPT 7.3): id, version, name, platforms, the download address resolved against the index, its SHA-256 and size.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/ModPlatform.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Kept only when every field passed launcher/Core/Rules/RepositoryRules.cs; Address is absolute and passed the address rule; Sha256 is upper case.
public sealed record RepositoryMod(
    [property: JsonPropertyName("id"), JsonPropertyOrder(1)] string Id,
    [property: JsonPropertyName("version"), JsonPropertyOrder(2)] string Version,
    [property: JsonPropertyName("name"), JsonPropertyOrder(3)] string Name,
    [property: JsonPropertyName("platforms"), JsonPropertyOrder(4)] IReadOnlyList<ModPlatform> Platforms,
    [property: JsonPropertyName("url"), JsonPropertyOrder(5)] string Address,
    [property: JsonPropertyName("sha256"), JsonPropertyOrder(6)] string Sha256,
    [property: JsonPropertyName("size"), JsonPropertyOrder(7)] long Size)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
