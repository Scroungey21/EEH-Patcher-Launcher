// FILE: launcher/Core/Shapes/GameplayMode.cs
// WHAT: The Gameplay mode a profile is in (BUILD_PROMPT 5.5): Faithful restoration (every gameplay modification off) or Custom; derived from the flags and the locks, never stored on its own.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Derived from the gameplay rows (launcher/Core/Rules/GameplayRules.cs ModeOf): Custom while any gameplay modification is on, a locked-on one included
// (a patch that cannot switch is not faithful); Faithful when every one is off. Choosing a mode is gameplay-set {"mode"} (Phase 5).
// Phase 6: an enabled mod of class gameplay_modification also makes it Custom, and choosing Faithful switches those mods off ("Faithful means none").
[JsonConverter(typeof(JsonStringEnumConverter<GameplayMode>))]
public enum GameplayMode
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    // Every gameplay_modification patch is off: the game as shipped, only made to work offline.
    [JsonStringEnumMemberName("faithful")]
    Faithful,

    // At least one gameplay_modification patch is on.
    [JsonStringEnumMemberName("custom")]
    Custom,
}
