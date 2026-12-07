// FILE: launcher/Core/Shapes/SaveBackupReason.cs
// WHAT: Why a save backup was taken (BUILD_PROMPT 5.3): by hand, before a restore, reset, profile switch or recovery, the stored slot of a profile switched to, before a launch (Phase 4), or a deleted profile's kept backup.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

[JsonConverter(typeof(JsonStringEnumConverter<SaveBackupReason>))]
public enum SaveBackupReason
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    // Back up now on the Saves screen, or save-backup without a folder.
    [JsonStringEnumMemberName("manual")]
    Manual,

    // The live save, taken before save-restore wrote another one.
    [JsonStringEnumMemberName("before_restore")]
    BeforeRestore,

    // The live save, taken before save-reset removed it (Reset is undone by restoring this one).
    [JsonStringEnumMemberName("before_reset")]
    BeforeReset,

    // The live save of the profile being left, taken before a profile switch, in that profile's backups.
    [JsonStringEnumMemberName("before_switch")]
    BeforeSwitch,

    // The stored slot of the profile switched to, kept in that profile's backups once it is the live save and checked.
    [JsonStringEnumMemberName("switched_to")]
    SwitchedTo,

    // The live save, taken before recover put the sentinel's backup back.
    [JsonStringEnumMemberName("before_recover")]
    BeforeRecover,

    // Phase 4: the active profile's save, taken before Play starts epic.exe.
    [JsonStringEnumMemberName("before_play")]
    BeforePlay,

    // A deleted profile's kept backup in backups\deleted-profiles\ (never pruned).
    [JsonStringEnumMemberName("profile_deleted")]
    ProfileDeleted,
}
