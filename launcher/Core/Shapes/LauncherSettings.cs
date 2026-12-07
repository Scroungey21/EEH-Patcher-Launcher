// FILE: launcher/Core/Shapes/LauncherSettings.cs
// WHAT: The launcher's own settings file %LOCALAPPDATA%\EEHRestoration\settings.json: the last used game folder (BUILD_PROMPT 5.2 search order, 5.9) and, from Phase 3, how many save backups to keep per profile.
// ROLE: Shapes
// TALKS TO: nothing
// EDIT HERE: later settings of BUILD_PROMPT 5.9 (appearance, return to launcher, backups to keep, repository check) become more properties here.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// BackupsToKeep (BUILD_PROMPT 5.9 "backups to keep (30)"): save backups kept per profile in backups\saves\<profile id>\; null means the default 30,
// 0 or less means keep all. Pruning runs only after a newer backup was written and read back, and never touches backups\deleted-profiles\.
// ReturnToLauncher (Phase 4, BUILD_PROMPT 5.9 "return to launcher when the game closes (on)"): null means the default on; false leaves the launcher
// where it is when the game exits (the summary is still shown). Left out of the file while null, so older settings files read and write unchanged.
public sealed record LauncherSettings(
    [property: JsonPropertyName("gameFolder")] string? GameFolder = null,
    [property: JsonPropertyName("backupsToKeep")] int? BackupsToKeep = null,
    [property: JsonPropertyName("returnToLauncher"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? ReturnToLauncher = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
