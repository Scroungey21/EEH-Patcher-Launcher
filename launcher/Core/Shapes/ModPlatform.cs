// FILE: launcher/Core/Shapes/ModPlatform.cs
// WHAT: A platform a mod declares (BUILD_PROMPT 7.2 "platforms"): windows or android; an android-only mod installs but cannot be enabled before Phase 9b.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

[JsonConverter(typeof(JsonStringEnumConverter<ModPlatform>))]
public enum ModPlatform
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    [JsonStringEnumMemberName("windows")]
    Windows,

    [JsonStringEnumMemberName("android")]
    Android,
}
