// FILE: launcher/Core/Shapes/HealthBenchmark.cs
// WHAT: A dated benchmark snapshot with its overall score, coverage, failures and category scores.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/HealthCategory.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

public sealed record HealthBenchmark(
    [property: JsonPropertyName("time")] DateTimeOffset Time,
    [property: JsonPropertyName("overall")] decimal Overall,
    [property: JsonPropertyName("weightedCoverage")] decimal WeightedCoverage,
    [property: JsonPropertyName("failures")] int Failures,
    [property: JsonPropertyName("categories")] IReadOnlyList<HealthCategory> Categories)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none)

    // ===== 3. RUN: what executes when this file is used =====
    // (none)
}
