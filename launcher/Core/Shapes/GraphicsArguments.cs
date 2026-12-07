// FILE: launcher/Core/Shapes/GraphicsArguments.cs
// WHAT: The --json-args of graphics-set (BUILD_PROMPT 5.5): the game folder and the graphics options to change on the active profile; a value left out is not changed.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// ReShade, when given, is stored on the active profile and applied to the game folder at once (d3d9.dll <-> d3d9.dll.eeh-disabled, refused while
// epic.exe runs). Width and Height go together (both or neither) and must be 640..7680 by 480..4320 (DISPLAY_INVALID otherwise). Windowed is stored
// only. Unknown keys are refused (INVALID_ARGUMENT).
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record GraphicsArguments(
    [property: JsonPropertyName("path")] string? Path = null,
    [property: JsonPropertyName("reshade")] bool? Reshade = null,
    [property: JsonPropertyName("width")] int? Width = null,
    [property: JsonPropertyName("height")] int? Height = null,
    [property: JsonPropertyName("windowed")] bool? Windowed = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
