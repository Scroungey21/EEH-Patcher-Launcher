// FILE: launcher/Core/Shapes/AndroidBuildFile.cs
// WHAT: One file of an imported Android build as build.json lists it (BUILD_PROMPT 5.1.1): its role, its stored (canonical) name, its size and its SHA-256.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/AndroidFileRole.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Name is the canonical stored name, never the source's name (the XAPK calls the base com.gamevil.elements.apk, adb pull calls it base.apk), so
// every source of the same build gives the same list; the source's own names are only in AndroidSource.Description. Sha256 is upper-case hex,
// computed while the file was copied. The list is part of the build's comparison key (package, versionCode, versionName, files).
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AndroidBuildFile(
    [property: JsonPropertyName("role"), JsonPropertyOrder(1)] AndroidFileRole Role,
    [property: JsonPropertyName("name"), JsonPropertyOrder(2)] string Name,
    [property: JsonPropertyName("size"), JsonPropertyOrder(3)] long Size,
    [property: JsonPropertyName("sha256"), JsonPropertyOrder(4)] string Sha256)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
