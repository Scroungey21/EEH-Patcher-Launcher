// FILE: launcher/Core/Shapes/PatchOperation.cs
// WHAT: The game-file operations of the patch lifecycle (BUILD_PROMPT 5.2): repair, remove-patch and rollback; deploy names the older deploy.py backups. Used as a backup's reason and in the operation journal.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

[JsonConverter(typeof(JsonStringEnumConverter<PatchOperation>))]
public enum PatchOperation
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    // Re-patch the original into a work folder, back up, then put the fresh patch and the helper in place.
    [JsonStringEnumMemberName("repair")]
    Repair,

    // Back up, then copy Assembly-CSharp.dll.orig over Assembly-CSharp.dll (a copy, never a move) and remove EEHOffline.dll.
    [JsonStringEnumMemberName("remove_patch")]
    RemovePatch,

    // Back up the current files, then put a chosen backup's files back (so a rollback can itself be rolled back).
    [JsonStringEnumMemberName("rollback")]
    Rollback,

    // Only the reason of a restoration\backups\live_* folder: written by deploy.py, never by the launcher.
    [JsonStringEnumMemberName("deploy")]
    Deploy,
}
