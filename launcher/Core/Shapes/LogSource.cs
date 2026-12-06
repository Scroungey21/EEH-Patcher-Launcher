// FILE: launcher/Core/Shapes/LogSource.cs
// WHAT: The three log sources of the Logs screen (BUILD_PROMPT 5.8): the game's output_log.txt, the launcher's launcher.log and the patcher's last report.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

[JsonConverter(typeof(JsonStringEnumConverter<LogSource>))]
public enum LogSource
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    // <install>\epic_Data\output_log.txt
    [JsonStringEnumMemberName("game")]
    Game,

    // %LOCALAPPDATA%\EEHRestoration\launcher.log
    [JsonStringEnumMemberName("launcher")]
    Launcher,

    // Phase 1: patcher.log of the newest restoration/runs/*_verify_build folder.
    [JsonStringEnumMemberName("patcher")]
    Patcher,
}
