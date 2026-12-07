// FILE: launcher/Core/Shapes/AndroidImportArguments.cs
// WHAT: The --json-args of android-import (BUILD_PROMPT 5.1 Android import): the source kind, its path, files or phone serial, an explicit adb.exe for tests and the smoke, and whether a different build of the same version code may replace the stored one.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/AndroidSourceKind.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Which fields a kind needs (anything else given is INVALID_ARGUMENT): apk and xapk need "path" (the file), folder needs "path" (the folder),
// files needs "files" (one base APK, optional split APKs, at most one main and one patch OBB), adb takes an optional "serial" (needed when several
// devices are attached) and an optional "adb" (the adb.exe to run, and then the only one tried; without it PATH, then the stored settings
// adbPath). "replace" (default false) is the user's yes to the app's replace question; without it a different build of a stored version code
// is ANDROID_VERSION_EXISTS.
// The source files are only ever read. Unknown keys are refused.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AndroidImportArguments(
    [property: JsonPropertyName("source")] AndroidSourceKind? Source = null,
    [property: JsonPropertyName("path")] string? Path = null,
    [property: JsonPropertyName("files")] IReadOnlyList<string>? Files = null,
    [property: JsonPropertyName("serial")] string? Serial = null,
    [property: JsonPropertyName("adb")] string? Adb = null,
    [property: JsonPropertyName("replace")] bool Replace = false)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
