// FILE: launcher/Core/Shapes/FileDifference.cs
// WHAT: One game file that no longer matches the baseline manifest: its path, how it differs, who owns it, and both hashes and sizes.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/FileDifferenceKind.cs, launcher/Core/Shapes/FileOwner.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Path is game-relative with forward slashes, exactly as the manifest writes it. Hashes are upper-case hex; Actual* is null when the file is missing.
public sealed record FileDifference(
    [property: JsonPropertyName("path"), JsonPropertyOrder(1)] string Path,
    [property: JsonPropertyName("kind"), JsonPropertyOrder(2)] FileDifferenceKind Kind,
    [property: JsonPropertyName("owner"), JsonPropertyOrder(3)] FileOwner Owner,
    [property: JsonPropertyName("baselineSha256"), JsonPropertyOrder(4)] string BaselineSha256,
    [property: JsonPropertyName("actualSha256"), JsonPropertyOrder(5)] string? ActualSha256,
    [property: JsonPropertyName("baselineSize"), JsonPropertyOrder(6)] long BaselineSize,
    [property: JsonPropertyName("actualSize"), JsonPropertyOrder(7)] long? ActualSize)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
