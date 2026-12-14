// FILE: launcher/Core/Shapes/LauncherUpdateOutcome.cs
// WHAT: updates\outcome.json, how the last launcher swap ended (2026-12-13): an update or a "Go back", from which version to which, whether it worked or why not (everything was put back, or what could not be), and the set-aside folder that keeps the version it replaced (offered once as "Go back to <version>" when that version is the older one).
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Kind is "update" or "back"; Previous is the bare name of the folder under updates\previous\ (null after a failed swap). Unknown keys are refused.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record LauncherUpdateOutcome(
    [property: JsonPropertyName("kind"), JsonPropertyOrder(1)] string Kind,
    [property: JsonPropertyName("from"), JsonPropertyOrder(2)] string From,
    [property: JsonPropertyName("to"), JsonPropertyOrder(3)] string To,
    [property: JsonPropertyName("ok"), JsonPropertyOrder(4)] bool Ok,
    [property: JsonPropertyName("problem"), JsonPropertyOrder(5), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Problem,
    [property: JsonPropertyName("previous"), JsonPropertyOrder(6), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Previous,
    [property: JsonPropertyName("finishedUtc"), JsonPropertyOrder(7)] DateTimeOffset FinishedUtc)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
