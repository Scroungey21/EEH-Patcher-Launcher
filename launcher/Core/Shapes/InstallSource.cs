// FILE: launcher/Core/Shapes/InstallSource.cs
// WHAT: Where detect found the install (BUILD_PROMPT 5.2 search order): an explicit path argument, the last used folder, or a Steam library.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

[JsonConverter(typeof(JsonStringEnumConverter<InstallSource>))]
public enum InstallSource
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    // A folder given by the caller: the CLI's {"path": ...} or the folder picker.
    [JsonStringEnumMemberName("argument")]
    Argument,

    [JsonStringEnumMemberName("last_used")]
    LastUsed,

    [JsonStringEnumMemberName("steam_library")]
    SteamLibrary,
}
