// FILE: launcher/Core/Shapes/PatchStatus.cs
// WHAT: The result of patch-state (BUILD_PROMPT 7.4): the state, one plain sentence saying why, the hashes behind it, the patch counts and the verify run used as proof.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/PatchState.cs, launcher/Core/Shapes/PatchCounts.cs, launcher/Core/Shapes/PatchJournal.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Hashes are upper-case hex; screens shorten them to the first 16 characters in lower case, as the concept does.
// VerifiedSha256 is the proved fresh-patch hash (null without proof). ProofRun is the verify run folder name that proved it (the Phase 1 read-only proof), or null.
// Phase 2: VerifiedUtc is the time of the launcher's own re-patch (a patch\verified.json record) that proved it, or null; Interrupted is a left-over operation
// journal for this install (an earlier repair, remove-patch or rollback did not finish), or null. Both are written as null when absent.
public sealed record PatchStatus(
    [property: JsonPropertyName("state"), JsonPropertyOrder(1)] PatchState State,
    [property: JsonPropertyName("reason"), JsonPropertyOrder(2)] string Reason,
    [property: JsonPropertyName("liveSha256"), JsonPropertyOrder(3)] string? LiveSha256,
    [property: JsonPropertyName("originalSha256"), JsonPropertyOrder(4)] string? OriginalSha256,
    [property: JsonPropertyName("verifiedSha256"), JsonPropertyOrder(5)] string? VerifiedSha256,
    [property: JsonPropertyName("helperSha256"), JsonPropertyOrder(6)] string? HelperSha256,
    [property: JsonPropertyName("counts"), JsonPropertyOrder(7)] PatchCounts? Counts,
    [property: JsonPropertyName("proofRun"), JsonPropertyOrder(8)] string? ProofRun,
    [property: JsonPropertyName("verifiedUtc"), JsonPropertyOrder(9)] DateTimeOffset? VerifiedUtc = null,
    [property: JsonPropertyName("interrupted"), JsonPropertyOrder(10)] PatchJournal? Interrupted = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
