// FILE: launcher/Core/Shapes/ModLiveReading.cs
// WHAT: One remembered reading of a file the mods own (Phase 6, critique L3): its path, size, last write time and SHA-256, written by mod-apply and Play (which hash every file) to mods/live.json so mod-list can skip the hashing while size and time are unchanged.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Only a hint: Apply and Play always hash (BUILD_PROMPT 7.4); mod-list hashes again whenever the size or the time differs. Unknown keys are refused.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ModLiveReading(
    [property: JsonPropertyName("path"), JsonPropertyOrder(1)] string Path,
    [property: JsonPropertyName("size"), JsonPropertyOrder(2)] long Size,
    [property: JsonPropertyName("writtenUtc"), JsonPropertyOrder(3)] DateTimeOffset WrittenUtc,
    [property: JsonPropertyName("sha256"), JsonPropertyOrder(4)] string Sha256)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
