// FILE: launcher/Core/Shapes/ModListArguments.cs
// WHAT: The --json-args of mod-list (Phase 6): the game folder (else detected) and the profile (else the active one).
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/ModPlatform.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Unknown keys are refused (INVALID_ARGUMENT).
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ModListArguments(
    [property: JsonPropertyName("path")] string? Path = null,
    [property: JsonPropertyName("profile")] string? ProfileId = null,
    [property: JsonPropertyName("platform")] ModPlatform Platform = ModPlatform.Windows)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
