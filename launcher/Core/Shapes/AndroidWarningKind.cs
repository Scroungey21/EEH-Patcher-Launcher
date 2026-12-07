// FILE: launcher/Core/Shapes/AndroidWarningKind.cs
// WHAT: The checks of an Android import that warn but do not block (BUILD_PROMPT 5.1.1): no main OBB, an OBB whose version code differs from the APK's, an OBB folder adb could not read, and files a scan left out.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Warnings are kept in build.json and shown in plain words; they are never ErrorCode members (an import with a warning succeeds). Everything that
// refuses an import is an ErrorCode (ANDROID_SOURCE_INVALID, ANDROID_PACKAGE_MISMATCH, ...).
[JsonConverter(typeof(JsonStringEnumConverter<AndroidWarningKind>))]
public enum AndroidWarningKind
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    // The build has no main OBB: the game cannot load its data. The app then offers "Add the OBB file" (a files import of every stored APK plus the OBB,
    // which completes the build).
    [JsonStringEnumMemberName("main_obb_missing")]
    MainObbMissing,

    // An OBB's version code (from its name) is not the APK's version code. Expansion files keep the version code of the APK they were first
    // published with, so this can be right; it is shown, never refused.
    [JsonStringEnumMemberName("obb_version_mismatch")]
    ObbVersionMismatch,

    // adb could not list or read /sdcard/Android/obb/com.gamevil.elements/ (Permission denied on this Android version); the app asks for the OBB
    // another way. A folder that does not exist gives main_obb_missing instead.
    [JsonStringEnumMemberName("obb_unreadable")]
    ObbUnreadable,

    // The folder (or the APK's folder) held .apk or .obb files that do not belong to the imported build (another package or version code, a name
    // that is not main./patch.<version code>.<package>.obb, a second OBB of the same kind); the message names them.
    [JsonStringEnumMemberName("files_ignored")]
    FilesIgnored,
}
