// FILE: launcher/Core/Shapes/VerifyResult.cs
// WHAT: The outcome of verify (BUILD_PROMPT 5.2): a fresh patch of Assembly-CSharp.dll.orig compared byte for byte with the live DLL, the live helper compared with the reference helper, and every patch's status; everything verify_build.py records in the ledger.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/PatchCounts.cs, launcher/Core/Shapes/PatchOutcome.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Hashes are upper-case hex SHA-256, null when the file is missing. FreshSha256 is the DLL the patcher just wrote (null when it wrote none).
// PatcherRan: exit code 0 and a DLL written. IlValid: the patcher's validation line was printed. PatchedMatchesLive: fresh = live, byte for byte.
// HelperReferenceSha256 is the helper repair would deploy (Patcher\Helper\EEHOffline.dll next to eeh-core, or the one named in --json-args);
// HelperMatchesLive compares bytes (stricter than verify_build.py's old decompiled-text check, see launcher/DECISIONS.md).
// OutputFolder is where the fresh DLL, patch_report.json and patcher.log were kept (the --json-args outputFolder), or null when the work folder was deleted.
public sealed record VerifyResult(
    [property: JsonPropertyName("originalSha256"), JsonPropertyOrder(1)] string OriginalSha256,
    [property: JsonPropertyName("patcherSha256"), JsonPropertyOrder(2)] string? PatcherSha256,
    [property: JsonPropertyName("freshSha256"), JsonPropertyOrder(3)] string? FreshSha256,
    [property: JsonPropertyName("liveSha256"), JsonPropertyOrder(4)] string? LiveSha256,
    [property: JsonPropertyName("patchedMatchesLive"), JsonPropertyOrder(5)] bool PatchedMatchesLive,
    [property: JsonPropertyName("helperReferenceSha256"), JsonPropertyOrder(6)] string? HelperReferenceSha256,
    [property: JsonPropertyName("helperLiveSha256"), JsonPropertyOrder(7)] string? HelperLiveSha256,
    [property: JsonPropertyName("helperMatchesLive"), JsonPropertyOrder(8)] bool HelperMatchesLive,
    [property: JsonPropertyName("patcherRan"), JsonPropertyOrder(9)] bool PatcherRan,
    [property: JsonPropertyName("ilValid"), JsonPropertyOrder(10)] bool IlValid,
    [property: JsonPropertyName("counts"), JsonPropertyOrder(11)] PatchCounts? Counts,
    [property: JsonPropertyName("patches"), JsonPropertyOrder(12)] IReadOnlyList<PatchOutcome> Patches,
    [property: JsonPropertyName("outputFolder"), JsonPropertyOrder(13)] string? OutputFolder,
    [property: JsonPropertyName("seconds"), JsonPropertyOrder(14)] double Seconds)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
