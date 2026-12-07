// FILE: launcher/Core/Shapes/ApkArguments.cs
// WHAT: The --json-args of apk-record (BUILD_PROMPT 5.1 "Choose APK file"): the full path of the APK file the user chose.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Until BUILD_PROMPT 11 phase 9 exists the file is only hashed and recorded, never opened as an archive, copied or changed. Unknown keys are refused.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ApkArguments(
    [property: JsonPropertyName("file")] string? File = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
