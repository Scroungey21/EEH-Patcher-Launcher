// FILE: launcher/Core/Shapes/DisplayResolution.cs
// WHAT: One resolution the Display select offers (BUILD_PROMPT 5.5, concept "1280 x 720 / 1920 x 1080 / 2560 x 1440"): a width and a height in pixels.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

public sealed record DisplayResolution(
    [property: JsonPropertyName("width"), JsonPropertyOrder(1)] int Width,
    [property: JsonPropertyName("height"), JsonPropertyOrder(2)] int Height)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
