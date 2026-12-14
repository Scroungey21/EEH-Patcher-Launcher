// FILE: launcher/Core/Shapes/LauncherUpdateStatus.cs
// WHAT: What update-status and update-check print and Settings shows (2026-12-13, the launcher's own updates): this launcher's version and folder, whether that folder came from a release ZIP (its manifest is there, so it can be updated in place), the newest release found and whether it is later, whether the daily check is on, the older version kept for "Go back" (once), how the last swap ended, and whether a swap was interrupted.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/LauncherRelease.cs, launcher/Core/Shapes/LauncherUpdateOutcome.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Managed false: no eeh-launcher-files.json next to the program (a build from source), so the launcher offers the release page instead of an
// in-place update. GoBackVersion is null unless the kept previous version is older than this one and complete. ReadyVersion (fix stage, 2026-12-13) is
// a newer release already downloaded and staged, which the automatic install swaps in when the launcher closes; AutoInstall is that switch.
public sealed record LauncherUpdateStatus(
    [property: JsonPropertyName("version"), JsonPropertyOrder(1)] string Version,
    [property: JsonPropertyName("install"), JsonPropertyOrder(2)] string LauncherFolder,
    [property: JsonPropertyName("managed"), JsonPropertyOrder(3)] bool Managed,
    [property: JsonPropertyName("latest"), JsonPropertyOrder(4)] LauncherRelease? Latest,
    [property: JsonPropertyName("updateAvailable"), JsonPropertyOrder(5)] bool UpdateAvailable,
    [property: JsonPropertyName("updateCheck"), JsonPropertyOrder(6)] bool UpdateCheck,
    [property: JsonPropertyName("goBackVersion"), JsonPropertyOrder(7)] string? GoBackVersion,
    [property: JsonPropertyName("lastSwap"), JsonPropertyOrder(8)] LauncherUpdateOutcome? LastSwap,
    [property: JsonPropertyName("interrupted"), JsonPropertyOrder(9)] bool Interrupted,
    [property: JsonPropertyName("page"), JsonPropertyOrder(10)] string Page,
    [property: JsonPropertyName("readyVersion"), JsonPropertyOrder(11)] string? ReadyVersion = null,
    [property: JsonPropertyName("autoInstall"), JsonPropertyOrder(12)] bool AutoInstall = true)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
