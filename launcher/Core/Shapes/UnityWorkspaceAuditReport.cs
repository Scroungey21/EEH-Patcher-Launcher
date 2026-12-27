// FILE: launcher/Core/Shapes/UnityWorkspaceAuditReport.cs
// WHAT: Read-only comparison of indexed assets, GUIDs, and Unity project template files.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/UnityWorkspaceFileState.cs, launcher/Core/Shapes/UnityWorkspaceAuditEntry.cs, launcher/Core/Shapes/UnityWorkspaceProjectFile.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

public sealed record UnityWorkspaceAuditReport(
    [property: JsonPropertyName("workspaceFolder")] string WorkspaceFolder,
    [property: JsonPropertyName("platform")] string Platform,
    [property: JsonPropertyName("assetCount")] int AssetCount,
    [property: JsonPropertyName("content")] IReadOnlyDictionary<UnityWorkspaceFileState, int> Content,
    [property: JsonPropertyName("guids")] IReadOnlyDictionary<UnityWorkspaceFileState, int> Guids,
    [property: JsonPropertyName("changes")] IReadOnlyList<UnityWorkspaceAuditEntry> Changes,
    [property: JsonPropertyName("projectFiles")] IReadOnlyList<UnityWorkspaceProjectFile>? ProjectFiles = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none)
}
