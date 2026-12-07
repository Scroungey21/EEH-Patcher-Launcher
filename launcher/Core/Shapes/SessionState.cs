// FILE: launcher/Core/Shapes/SessionState.cs
// WHAT: The state of a Play session as the play command streams it (BUILD_PROMPT 7.1 {"type":"session","state":"starting|running|exited"}).
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

[JsonConverter(typeof(JsonStringEnumConverter<SessionState>))]
public enum SessionState
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    // The checks passed, the save is backed up and the sentinel is written; epic.exe is being started.
    [JsonStringEnumMemberName("starting")]
    Starting,

    // epic.exe runs; the line carries its process id. Sent once, right after the start.
    [JsonStringEnumMemberName("running")]
    Running,

    // epic.exe ended (closed, crashed, killed or force quit); the line carries its exit code and how the session ended.
    [JsonStringEnumMemberName("exited")]
    Exited,
}
