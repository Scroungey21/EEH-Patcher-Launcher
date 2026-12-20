// FILE: launcher/Core/Shapes/UnityWorkspaceExport.cs
// WHAT: Published Unity workspace paths and extraction totals returned to the desktop and CLI.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/ExtractProblem.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

public sealed record UnityWorkspaceExport(
    [property: JsonPropertyName("outputFolder")] string OutputFolder,
    [property: JsonPropertyName("manifestFile")] string ManifestFile,
    [property: JsonPropertyName("editorVersion")] string EditorVersion,
    [property: JsonPropertyName("assetCount")] int AssetCount,
    [property: JsonPropertyName("problems")] IReadOnlyList<ExtractProblem> Problems,
    [property: JsonPropertyName("problemCount")] int ProblemCount,
    [property: JsonPropertyName("assetBrowserFile")] string? AssetBrowserFile = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: a record only)
}
