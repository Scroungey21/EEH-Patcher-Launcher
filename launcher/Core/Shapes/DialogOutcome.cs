// FILE: launcher/Core/Shapes/DialogOutcome.cs
// WHAT: What happened to the Unity 4.6 "Configuration" dialog epic.exe shows on launch (ISS-009, BUILD_PROMPT 5.1): pressed by the launcher, never seen, or left to the caller.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// A dialog that is not seen within the dismissal window is not an error: the summary says so and the launcher log has a line. The user can still
// press Play! on it by hand.
[JsonConverter(typeof(JsonStringEnumConverter<DialogOutcome>))]
public enum DialogOutcome
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    // The launcher found the game's "... Configuration" window and pressed its "Play!" button.
    [JsonStringEnumMemberName("dismissed")]
    Dismissed,

    // No such window appeared (or no button answered) while the launcher looked for it, or the game ended first.
    [JsonStringEnumMemberName("not_seen")]
    NotSeen,

    // play was asked with dismissDialog false: the caller (the Phase 4 smoke, through game.py) dismisses it.
    [JsonStringEnumMemberName("left_to_caller")]
    LeftToCaller,
}
