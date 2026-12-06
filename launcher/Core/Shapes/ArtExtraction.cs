// FILE: launcher/Core/Shapes/ArtExtraction.cs
// WHAT: The result of extract-art (BUILD_PROMPT 4.4, 7.1): the art folder now in use, which textures were used, the files written, and where the replaced art folder was kept.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/ArtSource.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Files are the bare file names written into ArtFolder (key-art.jpg, ...). PreviousFolder is the kept art.previous folder, or null when there was no art before.
public sealed record ArtExtraction(
    [property: JsonPropertyName("artFolder"), JsonPropertyOrder(1)] string ArtFolder,
    [property: JsonPropertyName("source"), JsonPropertyOrder(2)] ArtSource Source,
    [property: JsonPropertyName("files"), JsonPropertyOrder(3)] IReadOnlyList<string> Files,
    [property: JsonPropertyName("previousFolder"), JsonPropertyOrder(4)] string? PreviousFolder)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
