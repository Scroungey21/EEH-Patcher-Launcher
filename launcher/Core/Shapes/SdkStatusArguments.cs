// FILE: launcher/Core/Shapes/SdkStatusArguments.cs
// WHAT: Optional explicit paths for the five read-only SDK checks.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SdkStatusArguments(
    [property: JsonPropertyName("adb")] string? Adb = null,
    [property: JsonPropertyName("unityEditor")] string? UnityEditor = null,
    [property: JsonPropertyName("javaHome")] string? JavaHome = null,
    [property: JsonPropertyName("androidSdk")] string? AndroidSdk = null,
    [property: JsonPropertyName("apktool")] string? Apktool = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none)

    // ===== 3. RUN: what executes when this file is used =====
    // (none)
}
