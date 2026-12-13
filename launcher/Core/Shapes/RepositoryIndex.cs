// FILE: launcher/Core/Shapes/RepositoryIndex.cs
// WHAT: A repository index as the launcher keeps it (BUILD_PROMPT 7.3): its name, the mods that passed the checks, and one sentence per entry that was dropped.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/RepositoryMod.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Built by launcher/Core/Rules/RepositoryRules.cs ParseIndex. Name is null when the index gives none (Browse then shows "Added repository").
public sealed record RepositoryIndex(
    [property: JsonPropertyName("name"), JsonPropertyOrder(1)] string? Name,
    [property: JsonPropertyName("mods"), JsonPropertyOrder(2)] IReadOnlyList<RepositoryMod> Mods,
    [property: JsonPropertyName("problems"), JsonPropertyOrder(3)] IReadOnlyList<string> Problems)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
