// FILE: launcher/Core/Shapes/LauncherSettings.cs
// WHAT: The launcher's own settings file %LOCALAPPDATA%\EEHRestoration\settings.json: the last used game folder (BUILD_PROMPT 5.2 search order, 5.9), from Phase 3 how many save backups to keep per profile, from Phase 4 whether to return to the launcher, and from Phase 9a the adb.exe the user pointed to, from Phase 6 the repositories and their check, and from 2026-12-13 the ReShade and launcher update checks.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/RepositorySetting.cs, launcher/Core/Shapes/AssetKind.cs
// EDIT HERE: later settings of BUILD_PROMPT 5.9 (appearance) become more properties here.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// BackupsToKeep (BUILD_PROMPT 5.9 "backups to keep (30)"): save backups kept per profile in backups\saves\<profile id>\; null means the default 30,
// 0 or less means keep all. Pruning runs only after a newer backup was written and read back, and never touches backups\deleted-profiles\.
// ReturnToLauncher (Phase 4, BUILD_PROMPT 5.9 "return to launcher when the game closes (on)"): null means the default on; false leaves the launcher
// where it is when the game exits (the summary is still shown). Left out of the file while null, so older settings files read and write unchanged.
// AdbPath (Phase 9a, BUILD_PROMPT 5.1 source 5 "else the user points to it"): the full path of the adb.exe chosen in Tools; looked at only when
// PATH has no adb.exe. Null (left out of the file) when the user never chose one.
// Repositories (Phase 6, BUILD_PROMPT 5.4 Browse): the repository indexes the user added, none by default; null (left out) when there are none.
// RepositoryCheck (Phase 6, BUILD_PROMPT 5.9 "automatic repository check (off)"): null means off; on, one background refresh at start-up, no download.
// ReshadeUpdateCheck (2026-12-13, the optional ReShade add-on): null means on; on, at most one check a day at start-up for a ReShade the launcher
// installed (never for one installed by the user, never a download); false turns it off.
// LauncherUpdateCheck (2026-12-13, the launcher's own updates): null means on; on, at most one read of the launcher's GitHub releases a day at start-up,
// never a download by itself; false turns it off (Check now in Settings still works).
// LauncherAutoInstall (fix stage, 2026-12-13, the user's "auto update ... swap on restart"): null means on; on, a newer release the start-up check finds
// is downloaded, checked against SHA256SUMS.txt and staged, and swapped in when the launcher closes; false leaves it to the Download and restart button.
public sealed record LauncherSettings(
    [property: JsonPropertyName("gameFolder")] string? GameFolder = null,
    [property: JsonPropertyName("backupsToKeep")] int? BackupsToKeep = null,
    [property: JsonPropertyName("returnToLauncher"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? ReturnToLauncher = null,
    [property: JsonPropertyName("adbPath"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AdbPath = null,
    [property: JsonPropertyName("repositories"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<RepositorySetting>? Repositories = null,
    [property: JsonPropertyName("repositoryCheck"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? RepositoryCheck = null,
    [property: JsonPropertyName("reshadeUpdateCheck"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? ReshadeUpdateCheck = null,
    [property: JsonPropertyName("launcherUpdateCheck"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? LauncherUpdateCheck = null,
    [property: JsonPropertyName("launcherAutoInstall"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? LauncherAutoInstall = null,
    [property: JsonPropertyName("extractFolder"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ExtractFolder = null,
    [property: JsonPropertyName("extractKinds"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<AssetKind>? ExtractKinds = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
