// FILE: launcher/Core/Shapes/ModPlan.cs
// WHAT: The reconcile plan (BUILD_PROMPT 5.4): the steps in execution order (damaged and blocked paths included), how many owned paths need nothing, and the refusal that stops the whole apply before anything is written.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/ModPlanStep.cs, launcher/Core/Shapes/ModProblem.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Built by launcher/Core/Rules/ModPlanRules.cs Plan. Refusal is MOD_RECORD_INVALID (the record was lost while mod bytes are live), MOD_APPLY_FAILED (a
// file is in use), MOD_BLOCKED (an op that does not fit, a link) or MOD_DAMAGED (reverting every mod while a file is damaged); null otherwise.
public sealed record ModPlan(
    [property: JsonPropertyName("steps"), JsonPropertyOrder(1)] IReadOnlyList<ModPlanStep> Steps,
    [property: JsonPropertyName("unchanged"), JsonPropertyOrder(2)] int Unchanged,
    [property: JsonPropertyName("refusal"), JsonPropertyOrder(3)] ModProblem? Refusal)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
