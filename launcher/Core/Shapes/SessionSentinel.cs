// FILE: launcher/Core/Shapes/SessionSentinel.cs
// WHAT: The crash sentinel <data folder>\session.sentinel (BUILD_PROMPT 6.5, 7.6): written before an operation writes the live save (and, from Phase 4, before Play starts the game), removed when it ends; one left over means it did not end, and names the checked backup that puts the save back as it was.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/SessionKind.cs, launcher/Core/Shapes/SaveOperation.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// ProfileId is the active profile when it started; BackupId and BackupFolder name its checked backup in backups\saves\<ProfileId>\ (taken before the
// sentinel is written, so a Phase 3 sentinel always names one). TargetProfileId is the profile a switch was going to (null otherwise). Operation is
// null for a Play session. Step is rewritten as the operation goes ("importing", "checking", "putting-back"). ProcessId is the writer (shown, never
// used to stop anything). SaveKey and SaveFolder are the save location the operation wrote (null in a sentinel written before the Phase 3 fix
// stage): recover "restore" refuses to write the backup into any other location. The same JSON is what recover prints. Unknown keys are refused on
// reading; missing ones read as null.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SessionSentinel(
    [property: JsonPropertyName("kind"), JsonPropertyOrder(1)] SessionKind Kind,
    [property: JsonPropertyName("operation"), JsonPropertyOrder(2)] SaveOperation? Operation,
    [property: JsonPropertyName("profileId"), JsonPropertyOrder(3)] string ProfileId,
    [property: JsonPropertyName("targetProfileId"), JsonPropertyOrder(4)] string? TargetProfileId,
    [property: JsonPropertyName("backupId"), JsonPropertyOrder(5)] string? BackupId,
    [property: JsonPropertyName("backupFolder"), JsonPropertyOrder(6)] string? BackupFolder,
    [property: JsonPropertyName("step"), JsonPropertyOrder(7)] string Step,
    [property: JsonPropertyName("startedUtc"), JsonPropertyOrder(8)] DateTimeOffset StartedUtc,
    [property: JsonPropertyName("processId"), JsonPropertyOrder(9)] int ProcessId,
    [property: JsonPropertyName("saveKey"), JsonPropertyOrder(10), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SaveKey = null,
    [property: JsonPropertyName("saveFolder"), JsonPropertyOrder(11), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SaveFolder = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
