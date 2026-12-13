// FILE: launcher/Core/Shapes/ModBadgeKind.cs
// WHAT: The kinds of badge a Mods row can carry (BUILD_PROMPT 5.4): it overrides an earlier mod, needs a mod, conflicts with one, is not installed, is Android only, or wants another restoration build.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Overrides is a warning (later wins, not a refusal); Needs, Conflicts and GameVersion are problems; NotInstalled and AndroidOnly are neutral.
[JsonConverter(typeof(JsonStringEnumConverter<ModBadgeKind>))]
public enum ModBadgeKind
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    [JsonStringEnumMemberName("overrides")]
    Overrides,

    [JsonStringEnumMemberName("needs")]
    Needs,

    [JsonStringEnumMemberName("conflicts")]
    Conflicts,

    [JsonStringEnumMemberName("not-installed")]
    NotInstalled,

    [JsonStringEnumMemberName("android-only")]
    AndroidOnly,

    [JsonStringEnumMemberName("game-version")]
    GameVersion,
}
