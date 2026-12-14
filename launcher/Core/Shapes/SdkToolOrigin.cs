// FILE: launcher/Core/Shapes/SdkToolOrigin.cs
// WHAT: How the launcher found an outside tool such as adb.exe (BUILD_PROMPT 5.1 source 5, 5.6): given in the command's arguments, found on PATH, or the path the user pointed to (settings.json).
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// The search order is Argument, then Path, then Settings (BUILD_PROMPT 5.1: "found on PATH first, else the user points to it"); a given argument is the
// only candidate tried.
[JsonConverter(typeof(JsonStringEnumConverter<SdkToolOrigin>))]
public enum SdkToolOrigin
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    // The "adb" value of --json-args (the tests and the smoke run the fake adb this way).
    [JsonStringEnumMemberName("argument")]
    Argument,

    // The first PATH folder that holds adb.exe.
    [JsonStringEnumMemberName("path")]
    Path,

    // settings.json "adbPath", written when the user chose adb.exe in Tools.
    [JsonStringEnumMemberName("settings")]
    Settings,

    [JsonStringEnumMemberName("environment")]
    EnvironmentVariable,

    [JsonStringEnumMemberName("registry")]
    WindowsRegistry,

    [JsonStringEnumMemberName("knownFolder")]
    KnownFolder,
}
