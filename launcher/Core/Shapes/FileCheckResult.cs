// FILE: launcher/Core/Shapes/FileCheckResult.cs
// WHAT: The outcome of check-files (BUILD_PROMPT 5.2): how many baseline files were hashed, how many match, and the differences split into expected (patch or mods), volatile (the game's own log) and unexpected.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/FileDifference.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Baseline is the manifest's folder name, for example baseline_20261205_174743. Checked = Unchanged + every difference in the three lists.
public sealed record FileCheckResult(
    [property: JsonPropertyName("baseline"), JsonPropertyOrder(1)] string Baseline,
    [property: JsonPropertyName("checked"), JsonPropertyOrder(2)] int Checked,
    [property: JsonPropertyName("unchanged"), JsonPropertyOrder(3)] int Unchanged,
    [property: JsonPropertyName("expected"), JsonPropertyOrder(4)] IReadOnlyList<FileDifference> Expected,
    [property: JsonPropertyName("volatile"), JsonPropertyOrder(5)] IReadOnlyList<FileDifference> Volatile,
    [property: JsonPropertyName("unexpected"), JsonPropertyOrder(6)] IReadOnlyList<FileDifference> Unexpected)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
