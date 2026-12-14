// FILE: launcher/Core/Shapes/LaunchOptions.cs
// WHAT: What launch-options prints and the Gameplay and graphics panel shows (BUILD_PROMPT 5.5): the mode, the two switch lists, whether the patch can switch them (Phase 5) and why not, ReShade, the display options and the exact launch arguments Play will use.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/GameplayMode.cs, launcher/Core/Shapes/GameplayEntry.cs, launcher/Core/Shapes/ReshadeState.cs, launcher/Core/Shapes/ProfileDisplay.cs, launcher/Core/Shapes/DisplayResolution.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// ProfileId is the profile whose flags, display and reshade values these are (the active one for launch-options). ModeChoosable is true when the
// mode can be chosen, either segment: no gameplay row is locked on (named faithfulAvailable until the Phase 5 fix stage). FlagsSupported (Phase 5) is true when the game folder's patch was made by this launcher's patcher
// (patched_verified by a verify record) and the switch catalogue ships with it: only then are the rows switches and does Play accept a profile with a switch off;
// FlagsReason says why not (null when supported). ReShade is the game folder's state now (the profile's wish is applied at Play; ProfileReshade null: no wish, the folder is left as found). Resolutions is what
// the Display select offers: the monitor's modes when they can be read, else the concept's three. Arguments is the exact list Play passes to epic.exe,
// in restoration/tools/eeh/game.py's order (-screen-fullscreen, -screen-width, -screen-height). GameplayMods (Phase 6, H1) names the enabled mods of class
// gameplay_modification in load order (null or empty when none): they make the mode Custom, and choosing Faithful switches them off after a question.
public sealed record LaunchOptions(
    [property: JsonPropertyName("profileId"), JsonPropertyOrder(1)] string ProfileId,
    [property: JsonPropertyName("mode"), JsonPropertyOrder(2)] GameplayMode Mode,
    [property: JsonPropertyName("modeChoosable"), JsonPropertyOrder(3)] bool ModeChoosable,
    [property: JsonPropertyName("gameplay"), JsonPropertyOrder(4)] IReadOnlyList<GameplayEntry> Gameplay,
    [property: JsonPropertyName("comfort"), JsonPropertyOrder(5)] IReadOnlyList<GameplayEntry> Comfort,
    [property: JsonPropertyName("reshade"), JsonPropertyOrder(6)] ReshadeState Reshade,
    [property: JsonPropertyName("profileReshade"), JsonPropertyOrder(7)] bool? ProfileReshade,
    [property: JsonPropertyName("display"), JsonPropertyOrder(8)] ProfileDisplay Display,
    [property: JsonPropertyName("resolutions"), JsonPropertyOrder(9)] IReadOnlyList<DisplayResolution> Resolutions,
    [property: JsonPropertyName("arguments"), JsonPropertyOrder(10)] IReadOnlyList<string> Arguments,
    [property: JsonPropertyName("flagsSupported"), JsonPropertyOrder(11)] bool FlagsSupported = false,
    [property: JsonPropertyName("flagsReason"), JsonPropertyOrder(12)] string? FlagsReason = null,
    [property: JsonPropertyName("gameplayMods"), JsonPropertyOrder(13)] IReadOnlyList<string>? GameplayMods = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
