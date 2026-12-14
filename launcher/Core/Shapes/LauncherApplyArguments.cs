// FILE: launcher/Core/Shapes/LauncherApplyArguments.cs
// WHAT: The --json-args of update-apply (2026-12-13, the launcher's own updates), which the launcher starts from the incoming release folder: the launcher's folder to swap, the release folder to take (a staged update or the kept previous version), the process to wait for (the launcher that started it) and whether to start EEH.Launcher.exe afterwards.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// LauncherFolder and Source are full paths and both required. Pid null waits for nothing; otherwise the swap starts only once that process has exited
// (at most two minutes). Restart starts the launcher again from LauncherFolder, after a swap or after a rollback, so the user is never left without one.
// RecoverOnly (fix stage, 2026-12-13, the app's start after an interrupted swap) puts the old files back from updates\swap.json and swaps nothing.
// Unknown keys are refused.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record LauncherApplyArguments(
    [property: JsonPropertyName("install")] string? LauncherFolder = null,
    [property: JsonPropertyName("source")] string? Source = null,
    [property: JsonPropertyName("pid")] int? Pid = null,
    [property: JsonPropertyName("restart")] bool Restart = false,
    [property: JsonPropertyName("recoverOnly")] bool RecoverOnly = false)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
