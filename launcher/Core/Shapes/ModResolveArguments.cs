// FILE: launcher/Core/Shapes/ModResolveArguments.cs
// WHAT: The --json-args of mod-resolve (Phase 6): the game folder (else detected), the damaged file's game path, and the choice.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/ModResolveChoice.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Unknown keys are refused (INVALID_ARGUMENT).
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ModResolveArguments(
    [property: JsonPropertyName("path")] string? Path = null,
    [property: JsonPropertyName("file")] string? File = null,
    [property: JsonPropertyName("choice")] ModResolveChoice? Choice = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
