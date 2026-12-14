// FILE: launcher/Core/Shapes/ReshadeJournalEntry.cs
// WHAT: One game file a ReShade operation is about to change (2026-12-13), written into reshade\operation.json before the first game write: the game path, the bytes it will hold (null: deleted), the bytes it held (null: absent) and the name of the kept copy of those bytes in the operation's work folder, so a crash or a failure puts it back.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Path is the real game path (d3d9.dll.eeh-disabled while the switch is off). Kept is a bare file name inside ReshadeJournal.WorkFolder; null when
// the file was absent before. Unknown keys are refused.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReshadeJournalEntry(
    [property: JsonPropertyName("path"), JsonPropertyOrder(1)] string Path,
    [property: JsonPropertyName("sha256"), JsonPropertyOrder(2)] string? Sha256,
    [property: JsonPropertyName("previousSha256"), JsonPropertyOrder(3)] string? PreviousSha256,
    [property: JsonPropertyName("kept"), JsonPropertyOrder(4)] string? Kept)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
