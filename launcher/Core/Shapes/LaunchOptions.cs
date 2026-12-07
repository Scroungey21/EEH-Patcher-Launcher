// FILE: launcher/Core/Shapes/LaunchOptions.cs
// WHAT: What launch-options prints and the Gameplay and graphics panel shows (BUILD_PROMPT 5.5): the mode, the two patch lists, ReShade, the display options and the exact launch arguments Play will use.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/GameplayMode.cs, launcher/Core/Shapes/GameplayEntry.cs, launcher/Core/Shapes/ReshadeState.cs, launcher/Core/Shapes/ProfileDisplay.cs, launcher/Core/Shapes/DisplayResolution.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// ProfileId is the active profile, whose display and reshade values these are. FaithfulAvailable is false while any gameplay modification is locked
// on (ISS-005): the mode can still be Faithful (a locked row is not a choice), but it is not fully faithful today, so the ISS-005 note shows. ReShade is the game folder's state now (the profile's wish is applied at
// Play). Resolutions is what the Display select offers: the monitor's modes when they can be read, else the concept's three. Arguments is the exact
// list Play passes to epic.exe, in restoration/tools/eeh/game.py's order (-screen-fullscreen, -screen-width, -screen-height).
public sealed record LaunchOptions(
    [property: JsonPropertyName("profileId"), JsonPropertyOrder(1)] string ProfileId,
    [property: JsonPropertyName("mode"), JsonPropertyOrder(2)] GameplayMode Mode,
    [property: JsonPropertyName("faithfulAvailable"), JsonPropertyOrder(3)] bool FaithfulAvailable,
    [property: JsonPropertyName("gameplay"), JsonPropertyOrder(4)] IReadOnlyList<GameplayEntry> Gameplay,
    [property: JsonPropertyName("comfort"), JsonPropertyOrder(5)] IReadOnlyList<GameplayEntry> Comfort,
    [property: JsonPropertyName("reshade"), JsonPropertyOrder(6)] ReshadeState Reshade,
    [property: JsonPropertyName("profileReshade"), JsonPropertyOrder(7)] bool ProfileReshade,
    [property: JsonPropertyName("display"), JsonPropertyOrder(8)] ProfileDisplay Display,
    [property: JsonPropertyName("resolutions"), JsonPropertyOrder(9)] IReadOnlyList<DisplayResolution> Resolutions,
    [property: JsonPropertyName("arguments"), JsonPropertyOrder(10)] IReadOnlyList<string> Arguments)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
