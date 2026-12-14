// FILE: launcher/Core/Shapes/ReshadeJournal.cs
// WHAT: <data folder>\reshade\operation.json (2026-12-13): a ReShade install, update, adopt or remove that has begun writing the game folder, with its work folder (the kept bytes), every file it changes and the record as it was before, so the next ReShade operation, or the status read, finds an interrupted one and rolls it back.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/ReshadeJournalEntry.cs, launcher/Core/Shapes/ReshadeRecord.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Written durably (flushed, then moved) before the first game write and deleted after the record; WorkFolder is the full path of
// reshade\work-<stamp>\. GameFolder is the game folder's full path. PreviousRecord is installed.json as it was before (null: there was none); a rollback writes it back (or deletes the record), so
// the record always describes the files on disk. Unknown keys are refused.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReshadeJournal(
    [property: JsonPropertyName("install"), JsonPropertyOrder(1)] string GameFolder,
    [property: JsonPropertyName("operation"), JsonPropertyOrder(2)] string Operation,
    [property: JsonPropertyName("startedUtc"), JsonPropertyOrder(3)] DateTimeOffset StartedUtc,
    [property: JsonPropertyName("workFolder"), JsonPropertyOrder(4)] string WorkFolder,
    [property: JsonPropertyName("entries"), JsonPropertyOrder(5)] IReadOnlyList<ReshadeJournalEntry> Entries,
    [property: JsonPropertyName("previousRecord"), JsonPropertyOrder(6)] ReshadeRecord? PreviousRecord)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
