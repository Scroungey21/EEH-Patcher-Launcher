// FILE: launcher/Core/Shapes/ExtractArguments.cs
// WHAT: The --json-args of extract: the game folder (detected when absent), the output folder (required), the kinds to write (all when absent), what to do with existing files (skip when absent) and the asset file names to read (every game asset file when absent).
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/AssetKind.cs, launcher/Core/Shapes/ExistingFilePolicy.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// An unknown JSON property is refused (INVALID_ARGUMENT), so a misspelt "output" never writes somewhere unexpected.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ExtractArguments(
    [property: JsonPropertyName("path")] string? Path = null,
    [property: JsonPropertyName("output")] string? Output = null,
    [property: JsonPropertyName("kinds")] IReadOnlyList<AssetKind>? Kinds = null,
    [property: JsonPropertyName("existing")] ExistingFilePolicy? Existing = null,
    [property: JsonPropertyName("sources")] IReadOnlyList<string>? Sources = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
