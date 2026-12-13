// FILE: launcher/Core/Shapes/DeployedState.cs
// WHAT: Whether a mods/deployed.json entry is proved (deployed) or names a game write that was started and not yet proved (writing).
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// A writing entry is flushed to disk before its game write starts, so the record itself is the crash journal: the next mod operation compares the
// live file with the entry's sha256 (finished) and previousSha256 (nothing happened); anything else shows as damaged.
[JsonConverter(typeof(JsonStringEnumConverter<DeployedState>))]
public enum DeployedState
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    [JsonStringEnumMemberName("deployed")]
    Deployed,

    [JsonStringEnumMemberName("writing")]
    Writing,
}
