// FILE: launcher/Core/Shapes/BaselineEntry.cs
// WHAT: One row of the baseline manifest restoration/backups/baseline_*/game_files_manifest.json: a game-relative path with forward slashes, its size and its upper-case SHA-256 (mtime is not read).
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// The JSON names match the manifest file, so the manifest deserializes straight into a list of these.
public sealed record BaselineEntry(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("size")] long Size,
    [property: JsonPropertyName("sha256")] string Sha256)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
