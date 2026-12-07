// FILE: launcher/Core/Shapes/AndroidBuildEntry.cs
// WHAT: One row of android-list (BUILD_PROMPT 5.1.1): an imported build and the full path of its folder <data folder>\android\<versionCode>\.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/AndroidBuild.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// android-list returns these newest version code first; a folder whose build.json cannot be read is listed by name under "unreadable" instead.
public sealed record AndroidBuildEntry(
    [property: JsonPropertyName("folder"), JsonPropertyOrder(1)] string Folder,
    [property: JsonPropertyName("build"), JsonPropertyOrder(2)] AndroidBuild Build)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
