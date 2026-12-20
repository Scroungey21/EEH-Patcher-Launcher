// FILE: launcher/Core/Shapes/AndroidCompatibilityArguments.cs
// WHAT: Arguments for checking the imported Android build against connected devices.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AndroidCompatibilityArguments(
    [property: JsonPropertyName("versionCode")] int? VersionCode = null,
    [property: JsonPropertyName("adb")] string? Adb = null,
    [property: JsonPropertyName("serial")] string? Serial = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none)
}
