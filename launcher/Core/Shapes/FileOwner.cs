// FILE: launcher/Core/Shapes/FileOwner.cs
// WHAT: Who is allowed to change a game file (BUILD_PROMPT 5.2): the offline patch, an enabled mod, the game itself (its own log), or nobody.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// A difference in a Patch or Mod file is expected, in a GameLog file it is volatile (rewritten at every start), in an Unowned file it is unexpected.
[JsonConverter(typeof(JsonStringEnumConverter<FileOwner>))]
public enum FileOwner
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    [JsonStringEnumMemberName("unowned")]
    Unowned,

    [JsonStringEnumMemberName("patch")]
    Patch,

    [JsonStringEnumMemberName("mod")]
    Mod,

    [JsonStringEnumMemberName("game_log")]
    GameLog,
}
