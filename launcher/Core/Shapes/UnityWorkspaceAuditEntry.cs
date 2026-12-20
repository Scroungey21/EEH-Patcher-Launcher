// FILE: launcher/Core/Shapes/UnityWorkspaceAuditEntry.cs
// WHAT: An indexed asset with a content change, missing file, or changed Unity GUID.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/AssetKind.cs, launcher/Core/Shapes/UnityWorkspaceFileState.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

public sealed record UnityWorkspaceAuditEntry(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("kind")] AssetKind Kind,
    [property: JsonPropertyName("source")] string Source,
    [property: JsonPropertyName("pathId")] long PathId,
    [property: JsonPropertyName("contentState")] UnityWorkspaceFileState ContentState,
    [property: JsonPropertyName("guidState")] UnityWorkspaceFileState GuidState,
    [property: JsonPropertyName("originalSha256")] string OriginalSha256,
    [property: JsonPropertyName("currentSha256")] string? CurrentSha256,
    [property: JsonPropertyName("expectedGuid")] string ExpectedGuid,
    [property: JsonPropertyName("currentGuid")] string? CurrentGuid)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none)
}
