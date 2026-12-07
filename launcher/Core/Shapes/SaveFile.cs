// FILE: launcher/Core/Shapes/SaveFile.cs
// WHAT: One file inside a save backup folder as its backup.json records it: the path relative to the folder with forward slashes (save_registry.reg, had_key.txt, persistent/eeh_local.db, profile.json), its size and its SHA-256, so the backup can be read back and checked.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SaveFile(
    [property: JsonPropertyName("path"), JsonPropertyOrder(1)] string Path,
    [property: JsonPropertyName("size"), JsonPropertyOrder(2)] long Size,
    [property: JsonPropertyName("sha256"), JsonPropertyOrder(3)] string Sha256)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
