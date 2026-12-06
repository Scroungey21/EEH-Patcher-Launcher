// FILE: launcher/Core/Shapes/PatchJournal.cs
// WHAT: The operation journal (BUILD_PROMPT 6.5) written to <data folder>\patch\operation.json before a repair, remove-patch or rollback touches anything and removed after it ends; one left over means the operation was interrupted.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/PatchOperation.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Step is the progress step being run ("patching", "backing-up", "writing", "verifying", "restoring"); it is rewritten at each step. BackupId is the
// backup written before the first game write (null before that). TemporaryFiles are the game-relative *.eeh-writing files the step may leave in
// epic_Data/Managed; the next operation removes them. ProcessId is the eeh-core or launcher process that wrote it (shown, never used to stop anything).
// Unknown keys are refused on reading.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PatchJournal(
    [property: JsonPropertyName("operation"), JsonPropertyOrder(1)] PatchOperation Operation,
    [property: JsonPropertyName("installFolder"), JsonPropertyOrder(2)] string InstallFolder,
    [property: JsonPropertyName("backupId"), JsonPropertyOrder(3)] string? BackupId,
    [property: JsonPropertyName("step"), JsonPropertyOrder(4)] string Step,
    [property: JsonPropertyName("startedUtc"), JsonPropertyOrder(5)] DateTimeOffset StartedUtc,
    [property: JsonPropertyName("processId"), JsonPropertyOrder(6)] int ProcessId,
    [property: JsonPropertyName("temporaryFiles"), JsonPropertyOrder(7)] IReadOnlyList<string> TemporaryFiles)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
