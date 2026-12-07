// FILE: launcher/Core/Shapes/AndroidVersionArguments.cs
// WHAT: The --json-args of android-remove (BUILD_PROMPT 5.1.1): the version code of the imported build to delete.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Missing or not positive is INVALID_ARGUMENT; a version code with no folder is NOT_FOUND. Only <data folder>\android\<versionCode>\ is deleted.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AndroidVersionArguments(
    [property: JsonPropertyName("versionCode")] int? VersionCode = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
