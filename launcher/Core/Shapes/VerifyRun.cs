// FILE: launcher/Core/Shapes/VerifyRun.cs
// WHAT: One restoration/runs/<timestamp>_verify_build folder as read from disk: its result.json checks and write time, its patch report's counts and source hash, and whether that report is byte-identical to restoration/staging/patch_report.json.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/PatchCounts.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Checks holds every boolean of result.json by its own name (patcher_build, helper_build, patcher_ran, il_valid, patched_matches_live, helper_matches_live).
// Counts and SourceSha256 are null when the run has no readable patch_report.json. PatcherLog is the run's patcher.log path, or null.
// ResultWrittenUtc is result.json's write time (verify_build.py writes it last, after the patcher's output), or null when it is missing.
public sealed record VerifyRun(
    [property: JsonPropertyName("name"), JsonPropertyOrder(1)] string Name,
    [property: JsonPropertyName("checks"), JsonPropertyOrder(2)] IReadOnlyDictionary<string, bool> Checks,
    [property: JsonPropertyName("counts"), JsonPropertyOrder(3)] PatchCounts? Counts,
    [property: JsonPropertyName("sourceSha256"), JsonPropertyOrder(4)] string? SourceSha256,
    [property: JsonPropertyName("reportMatchesStaging"), JsonPropertyOrder(5)] bool ReportMatchesStaging,
    [property: JsonPropertyName("patcherLog"), JsonPropertyOrder(6)] string? PatcherLog,
    [property: JsonPropertyName("resultWrittenUtc"), JsonPropertyOrder(7)] DateTimeOffset? ResultWrittenUtc = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
