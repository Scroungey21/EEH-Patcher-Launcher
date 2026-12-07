// FILE: launcher/Core/Shapes/AndroidFileRole.cs
// WHAT: What one file of an imported Android build is (BUILD_PROMPT 5.1.1): the base APK, a split APK, the main OBB or the patch OBB.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// The role decides the stored name (the canonical names are in launcher/ARCHITECTURE.md section 9): base.apk, split_<split name>.apk,
// main.<version code>.<package>.obb, patch.<version code>.<package>.obb. There is no icon role: the XAPK's icon.png is never imported.
[JsonConverter(typeof(JsonStringEnumConverter<AndroidFileRole>))]
public enum AndroidFileRole
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    // The APK whose binary AndroidManifest.xml has no "split" attribute; exactly one per build.
    [JsonStringEnumMemberName("base")]
    Base,

    // An APK whose manifest has a "split" attribute (config.arm64_v8a and the like), with the base's package and version code.
    [JsonStringEnumMemberName("split")]
    Split,

    // main.<version code>.<package>.obb: the game's data; a build without one is imported with the main_obb_missing warning.
    [JsonStringEnumMemberName("main_obb")]
    MainObb,

    // patch.<version code>.<package>.obb: optional.
    [JsonStringEnumMemberName("patch_obb")]
    PatchObb,
}
