// FILE: launcher/Core/Shapes/ExtractArtArguments.cs
// WHAT: The --json-args of extract-art: the game folder (detected when absent), an optional folder of upscaled PNG exports, and an optional art folder (tests point it at a scratch folder).
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// UpscaledFolder null: <game>\_TextureUpscale\upscaled_png when it exists, else the original textures. ArtFolder null: %LOCALAPPDATA%\EEHRestoration\art.
// An unknown JSON property is refused (INVALID_ARGUMENT), so a misspelt "artFolder" never sends the art to the default folder.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ExtractArtArguments(
    [property: JsonPropertyName("path")] string? Path = null,
    [property: JsonPropertyName("upscaledFolder")] string? UpscaledFolder = null,
    [property: JsonPropertyName("artFolder")] string? ArtFolder = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
