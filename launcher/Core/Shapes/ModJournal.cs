// FILE: launcher/Core/Shapes/ModJournal.cs
// WHAT: mods/operation.json (Phase 6, BUILD_PROMPT 6.5, critique C1): written durably before a mod operation's first game write and removed after it ends; one left over means the operation was interrupted, and the next mod-apply, Play or remove-patch finishes it.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/ModOperationKind.cs, launcher/Core/Shapes/ModPendingWrite.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// InstallFolder is the folder as detected; ProcessId the eeh-core or launcher process that wrote it (shown, never used to stop anything). Pending
// names the write under way, null between writes. Freed (fix stage, review finding 33) lists the originals this run already proved free (each path
// was hash-checked to hold them again after a restore), rewritten with every pending write, so a crash leaves no stray the run had freed; recovery
// still deletes one only while no entry references it. Unknown keys are refused on reading.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ModJournal(
    [property: JsonPropertyName("operation"), JsonPropertyOrder(1)] ModOperationKind Operation,
    [property: JsonPropertyName("installFolder"), JsonPropertyOrder(2)] string InstallFolder,
    [property: JsonPropertyName("startedUtc"), JsonPropertyOrder(3)] DateTimeOffset StartedUtc,
    [property: JsonPropertyName("processId"), JsonPropertyOrder(4)] int ProcessId,
    [property: JsonPropertyName("pending"), JsonPropertyOrder(5)] ModPendingWrite? Pending = null,
    [property: JsonPropertyName("freed"), JsonPropertyOrder(6), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? Freed = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
