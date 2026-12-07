// FILE: launcher/Core/Shapes/AndroidWarning.cs
// WHAT: One warning of an Android import (BUILD_PROMPT 5.1.1 "each shown in plain words"): its kind and the plain sentence the app and the CLI show.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/AndroidWarningKind.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Message is written by the Rules (for example "There is no main OBB (main.914.com.gamevil.elements.obb): the game cannot load its data without it.").
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AndroidWarning(
    [property: JsonPropertyName("code"), JsonPropertyOrder(1)] AndroidWarningKind Code,
    [property: JsonPropertyName("message"), JsonPropertyOrder(2)] string Message)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
