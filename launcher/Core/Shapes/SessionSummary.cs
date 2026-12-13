// FILE: launcher/Core/Shapes/SessionSummary.cs
// WHAT: The data of play's result (BUILD_PROMPT 5.1 "show a one-line summary"): which profile and backup the session used, the process the launcher started, how long it ran, how it ended and whether the sentinel was kept.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/SessionEnding.cs, launcher/Core/Shapes/DialogOutcome.cs, launcher/Core/Shapes/ReshadeState.cs, launcher/Core/Shapes/ModSessionCounts.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// BackupId names the before_play backup in backups\saves\<ProfileId>\ (the one Restore backup puts back). Arguments is exactly what epic.exe got.
// ReShade is the folder's state the game started with. Seconds is EndedUtc - StartedUtc, whole seconds. SentinelKept is true for every ending but
// Normal: the recovery note is then pending. Sentence is the one line Home shows ("Welcome back. The session ended normally and the save was kept.").
// Mods (Phase 6) counts the files Play's reconcile wrote; left out of the JSON when the launcher has no mod state (a Phase 4 Play).
public sealed record SessionSummary(
    [property: JsonPropertyName("profileId"), JsonPropertyOrder(1)] string ProfileId,
    [property: JsonPropertyName("backupId"), JsonPropertyOrder(2)] string BackupId,
    [property: JsonPropertyName("processId"), JsonPropertyOrder(3)] int ProcessId,
    [property: JsonPropertyName("arguments"), JsonPropertyOrder(4)] IReadOnlyList<string> Arguments,
    [property: JsonPropertyName("reshade"), JsonPropertyOrder(5)] ReshadeState Reshade,
    [property: JsonPropertyName("startedUtc"), JsonPropertyOrder(6)] DateTimeOffset StartedUtc,
    [property: JsonPropertyName("endedUtc"), JsonPropertyOrder(7)] DateTimeOffset EndedUtc,
    [property: JsonPropertyName("seconds"), JsonPropertyOrder(8)] long Seconds,
    [property: JsonPropertyName("exitCode"), JsonPropertyOrder(9)] int ExitCode,
    [property: JsonPropertyName("ending"), JsonPropertyOrder(10)] SessionEnding Ending,
    [property: JsonPropertyName("dialog"), JsonPropertyOrder(11)] DialogOutcome Dialog,
    [property: JsonPropertyName("sentinelKept"), JsonPropertyOrder(12)] bool SentinelKept,
    [property: JsonPropertyName("sentence"), JsonPropertyOrder(13)] string Sentence,
    [property: JsonPropertyName("mods"), JsonPropertyOrder(14), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ModSessionCounts? Mods = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
