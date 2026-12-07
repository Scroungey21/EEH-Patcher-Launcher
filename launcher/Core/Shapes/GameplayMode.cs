// FILE: launcher/Core/Shapes/GameplayMode.cs
// WHAT: The Gameplay mode a profile is in (BUILD_PROMPT 5.5): Faithful restoration (every gameplay modification off) or Custom; derived from the flags and the locks, never stored on its own.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Until runtime flags exist (BUILD_PROMPT 11 phase 5, ISS-005) every gameplay modification is built into the patch and locked on, so the mode is
// always Custom and Faithful is shown but not choosable.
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
