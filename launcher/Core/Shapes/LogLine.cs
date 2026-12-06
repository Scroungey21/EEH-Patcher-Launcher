// FILE: launcher/Core/Shapes/LogLine.cs
// WHAT: One line of a log as the Logs screen shows it: its colour kind and its text.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/LogLineKind.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

public sealed record LogLine(
    [property: JsonPropertyName("kind"), JsonPropertyOrder(1)] LogLineKind Kind,
    [property: JsonPropertyName("text"), JsonPropertyOrder(2)] string Text)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
