// FILE: launcher/Core/Shapes/PatchWriteTarget.cs
// WHAT: One patch-owned game file that a repair, remove-patch or rollback puts in place: where it goes, where its bytes come from, and their SHA-256 (the write sequence of launcher/Core/Actions/PatchWriteActions.cs checks the file against it after writing).
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
namespace EEH.Core.Shapes;

// GamePath is game-relative (epic_Data/Managed/Assembly-CSharp.dll or epic_Data/Managed/EEHOffline.dll). SourcePath is the full path of the bytes to copy
// (a fresh patch, the .orig, the shipped helper or a backup's file); null means the file must end absent. Sha256 is upper-case hex, null with no source.
// Never serialized (internal to one operation).
public sealed record PatchWriteTarget(string GamePath, string? SourcePath, string? Sha256)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
