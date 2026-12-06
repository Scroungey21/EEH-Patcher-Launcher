// FILE: launcher/Core/Shapes/LauncherSettings.cs
// WHAT: The launcher's own settings file %LOCALAPPDATA%\EEHRestoration\settings.json; in Phase 1 only the last used game folder (BUILD_PROMPT 5.2 search order, 5.9).
// ROLE: Shapes
// TALKS TO: nothing
// EDIT HERE: later settings of BUILD_PROMPT 5.9 (appearance, return to launcher, backups to keep, repository check) become more properties here.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

public sealed record LauncherSettings(
    [property: JsonPropertyName("gameFolder")] string? GameFolder = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
