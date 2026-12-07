// FILE: launcher/Core/Shapes/AndroidDebugBridgeArguments.cs
// WHAT: The --json-args of android-devices and sdk-status (BUILD_PROMPT 5.1 source 5, 5.6): an optional explicit adb.exe, used by the tests and the smoke to run the fake adb.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Without "adb" the launcher looks on PATH first, then the settings.json adbPath the user pointed to; a given "adb" is the only one tried (no fall back,
// so a test naming a fake or a missing file never reaches the real adb). It never downloads adb. Unknown keys are refused.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AndroidDebugBridgeArguments(
    [property: JsonPropertyName("adb")] string? Adb = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
