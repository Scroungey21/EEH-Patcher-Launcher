// FILE: launcher/Core/Shapes/PatchState.cs
// WHAT: The patch state machine of BUILD_PROMPT 7.4, recomputed from hashes on every start and never cached as truth.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

[JsonConverter(typeof(JsonStringEnumConverter<PatchState>))]
public enum PatchState
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    // No live Assembly-CSharp.dll.
    [JsonStringEnumMemberName("not_found")]
    NotFound,

    // The live DLL equals Assembly-CSharp.dll.orig (never the baseline manifest).
    [JsonStringEnumMemberName("original")]
    Original,

    // The live DLL equals a fresh patch of the original (Phase 1: proved read-only, see launcher/DECISIONS.md).
    [JsonStringEnumMemberName("patched_verified")]
    PatchedVerified,

    // The live DLL equals a different known build (the baseline's or a deploy backup's).
    [JsonStringEnumMemberName("patched_outdated")]
    PatchedOutdated,

    // The live DLL hash is unknown.
    [JsonStringEnumMemberName("modified")]
    Modified,
}
