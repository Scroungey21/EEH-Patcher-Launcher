// FILE: launcher/Core/Shapes/ReshadeFile.cs
// WHAT: One game file the launcher wrote for the optional ReShade add-on (2026-12-13): its game-relative path with forward slashes, its upper-case SHA-256 and size, as reshade\installed.json records it, so Update and Remove touch only files that still hold these bytes.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// The DLL is recorded under its role name "d3d9.dll" even while the on/off switch has renamed it to d3d9.dll.eeh-disabled (the rename keeps the bytes).
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReshadeFile(
    [property: JsonPropertyName("path"), JsonPropertyOrder(1)] string Path,
    [property: JsonPropertyName("sha256"), JsonPropertyOrder(2)] string Sha256,
    [property: JsonPropertyName("size"), JsonPropertyOrder(3)] long Size)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
