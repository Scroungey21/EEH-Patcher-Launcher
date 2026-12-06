// FILE: launcher/Core/Shapes/ProgressLine.cs
// WHAT: One progress report of a running action; serializes to {"type":"progress","step":..,"done":..,"total":..} (BUILD_PROMPT 7.1).
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

public sealed record ProgressLine(
    [property: JsonPropertyName("step"), JsonPropertyOrder(1)] string Step,
    [property: JsonPropertyName("done"), JsonPropertyOrder(2)] int Done,
    [property: JsonPropertyName("total"), JsonPropertyOrder(3)] int Total)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    [JsonPropertyName("type"), JsonPropertyOrder(0)]
    public string Type => "progress";

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
