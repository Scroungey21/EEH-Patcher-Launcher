// FILE: launcher/Core/Shapes/ModStoreFile.cs
// WHAT: One payload file of an installed mod as the store recorded it at install (mods/<id>/<version>/store.json): game path, size and SHA-256 of the extracted bytes.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Sha256 is upper-case hex, hashed while extracting. Unknown keys are refused on reading.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ModStoreFile(
    [property: JsonPropertyName("path"), JsonPropertyOrder(1)] string Path,
    [property: JsonPropertyName("size"), JsonPropertyOrder(2)] long Size,
    [property: JsonPropertyName("sha256"), JsonPropertyOrder(3)] string Sha256)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
