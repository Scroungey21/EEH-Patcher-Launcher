// FILE: launcher/Core/Shapes/RecoveryChoice.cs
// WHAT: The user's answer to the crash-recovery note (BUILD_PROMPT 5.3, concept #crashNote): keep the current save, or restore the backup the session sentinel names.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

[JsonConverter(typeof(JsonStringEnumConverter<RecoveryChoice>))]
public enum RecoveryChoice
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    // Keep current: the sentinel is removed; the live save and the backup both stay.
    [JsonStringEnumMemberName("keep")]
    Keep,

    // Restore backup: the live save is backed up (before_recover), the sentinel's backup is put back and checked, then the sentinel is removed.
    [JsonStringEnumMemberName("restore")]
    Restore,
}
