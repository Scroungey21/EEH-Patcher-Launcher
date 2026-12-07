// FILE: launcher/Core/Shapes/ExpansionFileName.cs
// WHAT: An OBB (APK expansion file) name taken apart (BUILD_PROMPT 5.1.1): main or patch, the version code in the name, and the package in the name.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/AndroidFileRole.cs

// ===== 1. SETUP: imports, settings, connections, tools =====

namespace EEH.Core.Shapes;

// From "main.914.com.gamevil.elements.obb": Role MainObb, VersionCode 914, Package "com.gamevil.elements". Role is only MainObb or PatchObb. A name
// that does not have the form (main|patch).<digits>.<package>.obb (case ignored for "main", "patch" and ".obb") has no ExpansionFileName.
// The stored name is rebuilt from these three parts, so it is canonical. Never serialized.
public sealed record ExpansionFileName(AndroidFileRole Role, int VersionCode, string Package)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
