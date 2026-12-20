// FILE: launcher/Core/Shapes/HealthReport.cs
// WHAT: A read-only view of Windows and Android benchmark evidence and shared issues for one install.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/HealthBenchmark.cs, launcher/Core/Shapes/HealthEvidenceState.cs, launcher/Core/Shapes/HealthIssue.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

public sealed record HealthReport(
    [property: JsonPropertyName("benchmarkState")] HealthEvidenceState BenchmarkState,
    [property: JsonPropertyName("issuesState")] HealthEvidenceState IssuesState,
    [property: JsonPropertyName("benchmark")] HealthBenchmark? Benchmark,
    [property: JsonPropertyName("ledgerNewerThanBenchmark")] bool LedgerNewerThanBenchmark,
    [property: JsonPropertyName("openIssues")] IReadOnlyList<HealthIssue> OpenIssues,
    [property: JsonPropertyName("androidBenchmarkState")] HealthEvidenceState AndroidBenchmarkState = HealthEvidenceState.Missing,
    [property: JsonPropertyName("androidBenchmark")] HealthBenchmark? AndroidBenchmark = null,
    [property: JsonPropertyName("androidLedgerNewerThanBenchmark")] bool AndroidLedgerNewerThanBenchmark = false)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none)

    // ===== 3. RUN: what executes when this file is used =====
    // (none)
}
