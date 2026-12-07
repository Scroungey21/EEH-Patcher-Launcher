// FILE: launcher/Core/Shapes/AndroidManifestFacts.cs
// WHAT: What the launcher reads from an APK's binary AndroidManifest.xml (BUILD_PROMPT 5.1.1 [DEFAULT] "read in Rules"): the package, the version code and name, and the split name of a split APK.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====

namespace EEH.Core.Shapes;

// The output of AndroidManifestRules (pure, over the bytes). All four come from the attributes of the first <manifest> element: package and split
// have no namespace and no resource id; versionCode (resource id 0x0101021B, a typed int) and versionName (0x0101021C, a string) are matched by
// resource id first and by name in the android namespace second. Split is null for the base APK. The reference APK gives com.gamevil.elements,
// 914, "1.6.7", null. Never serialized.
public sealed record AndroidManifestFacts(string Package, int VersionCode, string VersionName, string? Split)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
