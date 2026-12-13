// FILE: launcher/Core/Shapes/DeployedOriginal.cs
// WHAT: What a game path held before any mod owned it (mods/deployed.json): present or not, its SHA-256 and size, and where its bytes are backed up (BUILD_PROMPT 5.4, 6.2).
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Captured once, when the path is first owned, and never replaced when ownership moves to another mod. Backup is the data-folder-relative path of
// the content-addressed copy (backups/mods/originals/<SHA-256>), null when the path was absent (an "add" mod). Zero mods puts exactly these bytes back,
// checked by hash. Unknown keys are refused on reading.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DeployedOriginal(
    [property: JsonPropertyName("present"), JsonPropertyOrder(1)] bool Present,
    [property: JsonPropertyName("sha256"), JsonPropertyOrder(2)] string? Sha256,
    [property: JsonPropertyName("size"), JsonPropertyOrder(3)] long? Size,
    [property: JsonPropertyName("backup"), JsonPropertyOrder(4)] string? Backup)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
