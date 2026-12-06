// FILE: launcher/Core/Shapes/PatchVerifyRecord.cs
// WHAT: One entry of <data folder>\patch\verified.json: a real re-patch made by verify or repair, so patch-state can say patched_verified at start without re-patching (about 12 s).
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/PatchCounts.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Evidence, not a cached state: patch-state still hashes the live files on every start and only compares them with this record.
// Keyed by (OriginalSha256, PatcherSha256): IlPatcher on this original gave PatchedSha256 with 0 failed patches and a valid IL check; HelperSha256 is
// the reference helper of that run. PatcherSha256 is the SHA-256 of the IlPatcher.dll that ran. A newer record with the same key replaces the older one.
// Unknown keys are refused on reading.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PatchVerifyRecord(
    [property: JsonPropertyName("originalSha256"), JsonPropertyOrder(1)] string OriginalSha256,
    [property: JsonPropertyName("patcherSha256"), JsonPropertyOrder(2)] string PatcherSha256,
    [property: JsonPropertyName("patchedSha256"), JsonPropertyOrder(3)] string PatchedSha256,
    [property: JsonPropertyName("helperSha256"), JsonPropertyOrder(4)] string HelperSha256,
    [property: JsonPropertyName("counts"), JsonPropertyOrder(5)] PatchCounts Counts,
    [property: JsonPropertyName("verifiedUtc"), JsonPropertyOrder(6)] DateTimeOffset VerifiedUtc)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
