// FILE: launcher/Core/Shapes/SaveOperation.cs
// WHAT: The save operations of Phase 3 (BUILD_PROMPT 5.3, 7.1): back up, restore, reset, switch profile and the restore a recovery does. Used in a SaveOperationResult and, for the four that write the live save, in the session sentinel.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

[JsonConverter(typeof(JsonStringEnumConverter<SaveOperation>))]
public enum SaveOperation
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    // save-backup: reads the live save only, so it never writes a sentinel.
    [JsonStringEnumMemberName("save_backup")]
    SaveBackup,

    [JsonStringEnumMemberName("save_restore")]
    SaveRestore,

    [JsonStringEnumMemberName("save_reset")]
    SaveReset,

    [JsonStringEnumMemberName("profile_switch")]
    ProfileSwitch,

    // recover with the choice "restore": puts the sentinel's backup back.
    [JsonStringEnumMemberName("recover_restore")]
    RecoverRestore,
}
