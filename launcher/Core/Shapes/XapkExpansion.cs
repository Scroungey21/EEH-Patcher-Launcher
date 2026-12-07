// FILE: launcher/Core/Shapes/XapkExpansion.cs
// WHAT: One entry of an XAPK manifest.json's "expansions" list (BUILD_PROMPT 5.1 source 2): the archive entry of an OBB, where Android installs it, and its install path.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====

namespace EEH.Core.Shapes;

// The reference XAPK: File and InstallPath "Android/obb/com.gamevil.elements/main.914.com.gamevil.elements.obb", InstallLocation "EXTERNAL_STORAGE".
// File names the archive entry to extract (checked by AndroidArchiveRules like every entry name); InstallLocation and InstallPath are kept as read
// (null when absent). Never serialized.
public sealed record XapkExpansion(string File, string? InstallLocation, string? InstallPath)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
