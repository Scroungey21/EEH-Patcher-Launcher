// FILE: launcher/Core/Shapes/AssetExtraction.cs
// WHAT: The result of extract: the output folder, the manifest file, the counts per kind (keyed by the kind's wire word), the first problems (at most 200) and how many there were in all, and the seconds the run took.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/AssetKind.cs, launcher/Core/Shapes/ExtractKindCount.cs, launcher/Core/Shapes/ExtractProblem.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

public sealed record AssetExtraction(
    [property: JsonPropertyName("outputFolder")] string OutputFolder,
    [property: JsonPropertyName("manifestFile")] string ManifestFile,
    [property: JsonPropertyName("seconds")] double Seconds,
    [property: JsonPropertyName("counts")] IReadOnlyDictionary<AssetKind, ExtractKindCount> Counts,
    [property: JsonPropertyName("problems")] IReadOnlyList<ExtractProblem> Problems,
    [property: JsonPropertyName("problemCount")] int ProblemCount)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
