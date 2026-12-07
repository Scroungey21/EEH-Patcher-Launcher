// FILE: launcher/Core/Shapes/SessionEnding.cs
// WHAT: How a Play session ended (BUILD_PROMPT 5.1): a normal quit, a Force quit the user confirmed, or an exit with an error (a crash or a kill from outside).
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Only Normal removes the session sentinel. The other two keep it, so the recovery note offers Keep current or Restore backup now and on the next
// start; nothing is ever restored silently. A launcher that dies mid-session writes no ending at all: its sentinel is found pending on next start.
[JsonConverter(typeof(JsonStringEnumConverter<SessionEnding>))]
public enum SessionEnding
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    // epic.exe exited with code 0 and no Force quit was asked for.
    [JsonStringEnumMemberName("normal")]
    Normal,

    // The user confirmed Force quit and the launcher ended the process it started (by its own handle, never by name).
    [JsonStringEnumMemberName("force_quit")]
    ForceQuit,

    // epic.exe exited with a code other than 0 without a Force quit: a crash, or a kill from outside the launcher (taskkill /F gives 1).
    [JsonStringEnumMemberName("exited_with_error")]
    ExitedWithError,
}
