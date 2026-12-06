// FILE: launcher/Core/Shapes/PatchOutcome.cs
// WHAT: One patch as IlPatcher's report lists it (patch_report.json "patches"[]): its name, applied / no-op / failed, and the error of a failed patch.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Status is the patcher's own word, kept as written ("applied", "no-op", "failed"); verify_build.py records one static.patch_applies ledger row
// per outcome with covers ["patch:<name>"], so the names must reach it unchanged. The report's changedMethods list is not carried.
public sealed record PatchOutcome(
    [property: JsonPropertyName("name"), JsonPropertyOrder(1)] string Name,
    [property: JsonPropertyName("status"), JsonPropertyOrder(2)] string Status,
    [property: JsonPropertyName("error"), JsonPropertyOrder(3)] string? Error)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
