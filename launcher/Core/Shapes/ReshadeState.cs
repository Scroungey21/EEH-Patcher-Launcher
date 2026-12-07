// FILE: launcher/Core/Shapes/ReshadeState.cs
// WHAT: Whether ReShade is on in a game folder (BUILD_PROMPT 5.5, ISS-015): read from d3d9.dll and d3d9.dll.eeh-disabled, the names restoration/tools/eeh/game.py uses.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

[JsonConverter(typeof(JsonStringEnumConverter<ReshadeState>))]
public enum ReshadeState
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    // <game>\d3d9.dll exists and d3d9.dll.eeh-disabled does not.
    [JsonStringEnumMemberName("on")]
    On,

    // <game>\d3d9.dll.eeh-disabled exists and d3d9.dll does not.
    [JsonStringEnumMemberName("off")]
    Off,

    // Neither file exists: ReShade is not installed, the switch is shown disabled and changing it is refused (RESHADE_NOT_INSTALLED).
    [JsonStringEnumMemberName("not_installed")]
    NotInstalled,

    // Both files exist: the launcher renames neither (no overwrite) and says so (RESHADE_CONFLICT); the user sorts it out.
    [JsonStringEnumMemberName("conflict")]
    Conflict,
}
