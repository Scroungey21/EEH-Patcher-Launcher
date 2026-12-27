// FILE: launcher/Core/Shapes/UnityWorkspaceProjectFile.cs
// WHAT: A workspace setup file compared with the supplied Unity project template.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/UnityWorkspaceFileState.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

public sealed record UnityWorkspaceProjectFile(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("state")] UnityWorkspaceFileState State,
    [property: JsonPropertyName("templateSha256")] string TemplateSha256,
    [property: JsonPropertyName("currentSha256")] string? CurrentSha256)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none)
}
