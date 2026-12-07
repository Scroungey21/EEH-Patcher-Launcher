// FILE: launcher/Core/Shapes/ProfileDisplay.cs
// WHAT: A profile's display options (BUILD_PROMPT 7.3 "display": {"width","height","windowed"}), given to epic.exe as launch arguments from Phase 4.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ProfileDisplay(
    [property: JsonPropertyName("width"), JsonPropertyOrder(1)] int Width,
    [property: JsonPropertyName("height"), JsonPropertyOrder(2)] int Height,
    [property: JsonPropertyName("windowed"), JsonPropertyOrder(3)] bool Windowed)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
