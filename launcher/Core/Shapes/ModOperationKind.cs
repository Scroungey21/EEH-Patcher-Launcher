// FILE: launcher/Core/Shapes/ModOperationKind.cs
// WHAT: Which mod operation wrote mods/operation.json (Phase 6, BUILD_PROMPT 6.5): an apply, a revert of every mod, a resolve of one damaged file, or a restore of set-aside files.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Shown in the launcher log and the unfinished-apply note; recovery treats every kind the same way.
[JsonConverter(typeof(JsonStringEnumConverter<ModOperationKind>))]
public enum ModOperationKind
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    // mod-apply, Play's reconcile.
    [JsonStringEnumMemberName("apply")]
    Apply,

    // mod-apply with revertAll, and remove-patch's revert of every mod.
    [JsonStringEnumMemberName("revert")]
    Revert,

    // mod-resolve: Redeploy or Keep of one damaged file.
    [JsonStringEnumMemberName("resolve")]
    Resolve,

    // mod-displaced-restore: set-aside files written back.
    [JsonStringEnumMemberName("restore")]
    Restore,
}
