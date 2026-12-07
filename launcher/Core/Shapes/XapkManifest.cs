// FILE: launcher/Core/Shapes/XapkManifest.cs
// WHAT: What the launcher reads from an XAPK's manifest.json (BUILD_PROMPT 5.1 source 2): the format version, package, version code and name, the expansions (OBB) list and the split APK list.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/XapkExpansion.cs, launcher/Core/Shapes/XapkSplit.cs

// ===== 1. SETUP: imports, settings, connections, tools =====

namespace EEH.Core.Shapes;

// The output of XapkManifestRules (pure, over the text). manifest.json writes version_code as a string ("914"); it is parsed to an int here. Every
// other key (name, locales_name, permissions, total_size, min_sdk_version, ...) is ignored. The base APK's binary manifest is the authority: a
// PackageName or VersionCode that disagrees with it refuses the XAPK (ANDROID_SOURCE_INVALID). Never serialized.
public sealed record XapkManifest(
    int XapkVersion,
    string PackageName,
    int VersionCode,
    string VersionName,
    IReadOnlyList<XapkExpansion> Expansions,
    IReadOnlyList<XapkSplit> SplitApks)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
