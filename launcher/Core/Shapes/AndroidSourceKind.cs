// FILE: launcher/Core/Shapes/AndroidSourceKind.cs
// WHAT: Where an Android build is imported from (BUILD_PROMPT 5.1 Android import, the five sources): an APK file, an XAPK file, separate files, a folder, or the phone over USB through adb.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Every source ends in the same imported build (BUILD_PROMPT 5.1.1); the kind is kept in build.json's "source" only, never in the comparison key.
[JsonConverter(typeof(JsonStringEnumConverter<AndroidSourceKind>))]
public enum AndroidSourceKind
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    // One .apk; its folder (and <folder>\Android\obb\<package>\) is then searched for its OBB files and split APKs.
    [JsonStringEnumMemberName("apk")]
    Apk,

    // One .xapk (a ZIP holding the APK, optional split APKs config.*.apk, manifest.json and Android/obb/<package>/*.obb).
    [JsonStringEnumMemberName("xapk")]
    Xapk,

    // One base APK, optional split APKs and one or two OBB files (main., patch.), picked together.
    [JsonStringEnumMemberName("files")]
    Files,

    // One folder, scanned at its top level and in Android\obb\<package>\ only.
    [JsonStringEnumMemberName("folder")]
    Folder,

    // The phone over USB: adb shell pm path, adb pull of every APK listed, then the OBB folder; read only on the phone.
    [JsonStringEnumMemberName("adb")]
    Adb,
}
