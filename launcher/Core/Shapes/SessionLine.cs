// FILE: launcher/Core/Shapes/SessionLine.cs
// WHAT: One session report of a running Play (BUILD_PROMPT 7.1); serializes to {"type":"session","state":..} plus the fields known at that state, and is what the Home session card follows.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/SessionState.cs, launcher/Core/Shapes/DialogOutcome.cs, launcher/Core/Shapes/SessionEnding.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// starting: {"type":"session","state":"starting"}. running: adds processId (the PID the launcher started and holds). exited: adds exitCode, dialog
// and ending. Fields not known at a state are left out, never written as null.
public sealed record SessionLine(
    [property: JsonPropertyName("state"), JsonPropertyOrder(1)] SessionState State,
    [property: JsonPropertyName("processId"), JsonPropertyOrder(2), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? ProcessId = null,
    [property: JsonPropertyName("exitCode"), JsonPropertyOrder(3), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? ExitCode = null,
    [property: JsonPropertyName("dialog"), JsonPropertyOrder(4), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DialogOutcome? Dialog = null,
    [property: JsonPropertyName("ending"), JsonPropertyOrder(5), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SessionEnding? Ending = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    [JsonPropertyName("type"), JsonPropertyOrder(0)]
    public string Type => "session";

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
