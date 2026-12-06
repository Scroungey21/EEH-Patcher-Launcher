// FILE: launcher/Core/Shapes/PatchEvidence.cs
// WHAT: Every hash, record and write time the patch-state rule needs, read from the game folder and the restoration folder by the connections; the rule itself reads nothing.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/VerifyRun.cs, launcher/Core/Shapes/PatchVerifyRecord.cs, launcher/Core/Shapes/PatchJournal.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// All hashes are upper-case hex SHA-256, null when the file is missing.
// LiveSha256: epic_Data/Managed/Assembly-CSharp.dll. OriginalSha256: Assembly-CSharp.dll.orig. HelperSha256: EEHOffline.dll.
// StagedSha256: restoration/staging/Assembly-CSharp.dll (the newest fresh patch of the original). NewestRun: the newest *_verify_build run, or null.
// KnownBuildSha256s: Assembly-CSharp.dll of the baseline manifest and of every restoration/backups/live_* folder (may include the original or the staged hash; the rule removes them).
// StagedHelperSha256: restoration/staging/helper-bin/EEHOffline.dll, the helper the verify run built. StagedWrittenUtc and StagedReportWrittenUtc: the write
// times of the staged DLL and of restoration/staging/patch_report.json (the patcher writes both within a second; null when missing).
// Phase 2: VerifyRecords are the data folder's patch\verified.json entries for this original (any patcher); ShippedPatcherSha256 is the IlPatcher.dll in
// Patcher\ next to the running program and ShippedHelperSha256 its Patcher\Helper\EEHOffline.dll (null when missing); Journal is a left-over operation
// journal for this install, or null. The launcher's own backups add nothing to KnownBuildSha256s (launcher/DECISIONS.md, Phase 2), and a live_* DLL counts
// only when it opens as the .NET assembly Assembly-CSharp (a truncated or foreign file adds no known build).
public sealed record PatchEvidence(
    [property: JsonPropertyName("liveSha256"), JsonPropertyOrder(1)] string? LiveSha256,
    [property: JsonPropertyName("originalSha256"), JsonPropertyOrder(2)] string? OriginalSha256,
    [property: JsonPropertyName("helperSha256"), JsonPropertyOrder(3)] string? HelperSha256,
    [property: JsonPropertyName("stagedSha256"), JsonPropertyOrder(4)] string? StagedSha256,
    [property: JsonPropertyName("newestRun"), JsonPropertyOrder(5)] VerifyRun? NewestRun,
    [property: JsonPropertyName("knownBuildSha256s"), JsonPropertyOrder(6)] IReadOnlyList<string> KnownBuildSha256s,
    [property: JsonPropertyName("stagedHelperSha256"), JsonPropertyOrder(7)] string? StagedHelperSha256 = null,
    [property: JsonPropertyName("stagedWrittenUtc"), JsonPropertyOrder(8)] DateTimeOffset? StagedWrittenUtc = null,
    [property: JsonPropertyName("stagedReportWrittenUtc"), JsonPropertyOrder(9)] DateTimeOffset? StagedReportWrittenUtc = null,
    [property: JsonPropertyName("verifyRecords"), JsonPropertyOrder(10)] IReadOnlyList<PatchVerifyRecord>? VerifyRecords = null,
    [property: JsonPropertyName("shippedPatcherSha256"), JsonPropertyOrder(11)] string? ShippedPatcherSha256 = null,
    [property: JsonPropertyName("shippedHelperSha256"), JsonPropertyOrder(12)] string? ShippedHelperSha256 = null,
    [property: JsonPropertyName("journal"), JsonPropertyOrder(13)] PatchJournal? Journal = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
