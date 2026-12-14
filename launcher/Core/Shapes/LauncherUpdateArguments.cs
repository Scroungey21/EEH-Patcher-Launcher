// FILE: launcher/Core/Shapes/LauncherUpdateArguments.cs
// WHAT: The --json-args of update-status, update-check, update-download and update-go-back (2026-12-13, the launcher's own updates): the launcher's folder (default: the folder eeh-core runs from), confirm (download and go-back) and restart (go-back: start the launcher again afterwards).
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Unknown keys are refused (INVALID_ARGUMENT). Confirm false (the default) answers what would happen and contacts nothing; confirm true downloads
// (update-download) or starts the swap back (update-go-back). The app passes its own folder; tests pass a scratch folder, never the test program's own.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record LauncherUpdateArguments(
    [property: JsonPropertyName("install")] string? LauncherFolder = null,
    [property: JsonPropertyName("confirm")] bool Confirm = false,
    [property: JsonPropertyName("restart")] bool Restart = false)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
