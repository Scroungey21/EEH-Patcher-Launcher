// FILE: launcher/Core/Shapes/ModPlanAction.cs
// WHAT: What the reconcile plan does with one game path: deploy, redeploy, restore the original, delete an added file, update the owner only, drop the record entry, or nothing because it is damaged or blocked.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Written in execution order: restores and deletes first (they free space), then redeploys, then deploys; Update and Drop write no game file.
// Rollback is a step of the plan that undoes a failed run, writing back the bytes a path held before the run.
[JsonConverter(typeof(JsonStringEnumConverter<ModPlanAction>))]
public enum ModPlanAction
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    // A path no mod owned becomes owned: its original is captured first, then the winning mod's bytes are written.
    [JsonStringEnumMemberName("deploy")]
    Deploy,

    // An owned path gets other bytes (another owner or version, a kept file whose owner changed, or a file put back outside the launcher).
    [JsonStringEnumMemberName("redeploy")]
    Redeploy,

    // An owned path no enabled mod wants: its original comes back from the originals store.
    [JsonStringEnumMemberName("restore")]
    Restore,

    // An owned path no enabled mod wants that did not exist before mods (an "add"): the file is deleted.
    [JsonStringEnumMemberName("delete")]
    Delete,

    // The bytes are already right; only the owner (id or version) in the record changes.
    [JsonStringEnumMemberName("update")]
    Update,

    // The path already holds its original and no mod wants it: the record entry goes, no game write.
    [JsonStringEnumMemberName("drop")]
    Drop,

    // Changed outside the launcher (neither the owner's bytes nor the original): skipped until the user chooses Redeploy or Keep.
    [JsonStringEnumMemberName("damaged")]
    Damaged,

    // The path cannot be written as asked (an op that does not fit the game, a link); the whole apply is refused.
    [JsonStringEnumMemberName("blocked")]
    Blocked,

    // Undoes a finished step of a failed run.
    [JsonStringEnumMemberName("rollback")]
    Rollback,
}
