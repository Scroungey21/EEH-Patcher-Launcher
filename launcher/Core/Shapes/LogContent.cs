// FILE: launcher/Core/Shapes/LogContent.cs
// WHAT: One log source as read for the Logs screen: which source, the file it came from, whether it exists, whether only its tail was kept, and its classified lines.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/LogSource.cs, launcher/Core/Shapes/LogLine.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Path is null when the source has no file yet (for example no verify run for the Patcher). A missing file is not an error: Exists is false and Lines is empty.
public sealed record LogContent(
    [property: JsonPropertyName("source"), JsonPropertyOrder(1)] LogSource Source,
    [property: JsonPropertyName("path"), JsonPropertyOrder(2)] string? Path,
    [property: JsonPropertyName("exists"), JsonPropertyOrder(3)] bool Exists,
    [property: JsonPropertyName("truncated"), JsonPropertyOrder(4)] bool Truncated,
    [property: JsonPropertyName("lines"), JsonPropertyOrder(5)] IReadOnlyList<LogLine> Lines)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
