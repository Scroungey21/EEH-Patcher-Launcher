// FILE: launcher/Core/Shapes/PlayArguments.cs
// WHAT: The --json-args of play (BUILD_PROMPT 5.1, 7.1): an optional game folder, and whether the launcher dismisses the Unity configuration dialog itself.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Path null detects the install like detect does. DismissDialog true (the default, and the only value the app uses) presses the dialog's "Play!"
// button the way restoration/tools/eeh/game.py does; false leaves the dialog to the caller, so the Phase 4 smoke can prove game.py's own dismissal
// against the same launch (BUILD_PROMPT 8 point 4: both copies checked by one scenario). Unknown keys are refused (INVALID_ARGUMENT).
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PlayArguments(
    [property: JsonPropertyName("path")] string? Path = null,
    [property: JsonPropertyName("dismissDialog")] bool DismissDialog = true)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
