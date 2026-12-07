// FILE: launcher/Core/Shapes/SaveSource.cs
// WHAT: Where a checked save copy comes from (BUILD_PROMPT 6.2): the live save, a save folder (a backup, a stored slot, a deleted profile's backup), or nothing (a first launch); SaveBackupRules.CopySourceOf chooses it, the save actions copy from it. Never written to JSON.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
namespace EEH.Core.Shapes;

public enum SaveSource
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    // The live registry key and LocalLow folder, exported in the SaveGuard layout.
    Live,

    // A folder in the SaveGuard layout, copied with its files compared.
    Folder,

    // No save at all: had_key.txt "0" alone.
    FirstLaunch,
}
