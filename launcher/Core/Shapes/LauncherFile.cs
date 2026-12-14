// FILE: launcher/Core/Shapes/LauncherFile.cs
// WHAT: One file of a launcher release (2026-12-13): its path inside the release folder (forward slashes), its SHA-256 and its size, as the release manifest eeh-launcher-files.json lists it.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Sha256 is upper-case hex. Unknown keys are refused.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record LauncherFile(
    [property: JsonPropertyName("path"), JsonPropertyOrder(1)] string Path,
    [property: JsonPropertyName("sha256"), JsonPropertyOrder(2)] string Sha256,
    [property: JsonPropertyName("size"), JsonPropertyOrder(3)] long Size)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
