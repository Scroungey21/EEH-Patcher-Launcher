// FILE: launcher/Core/Shapes/PatcherRun.cs
// WHAT: What one IlPatcher run gave, as the IlPatcher connection read it: whether it started, its exit code and text output, the report's patches and source hash, the written DLL's hash and the IL validation line.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/PatchOutcome.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Started false means the program could not be run at all (Problem says why). Output is stdout and stderr as printed (patcher.log). Patches and
// SourceSha256 come from the report (null when it was not written). OutputSha256 is the written Assembly-CSharp.dll (null when none was written,
// which IlPatcher guarantees on any failed patch). IlValid is true when the output holds "[validate] all branch/switch/handler targets present".
// PatcherSha256 identifies the patcher build: the SHA-256 of the IlPatcher.dll next to the program that ran.
public sealed record PatcherRun(
    [property: JsonPropertyName("started"), JsonPropertyOrder(1)] bool Started,
    [property: JsonPropertyName("exitCode"), JsonPropertyOrder(2)] int? ExitCode,
    [property: JsonPropertyName("output"), JsonPropertyOrder(3)] string Output,
    [property: JsonPropertyName("patches"), JsonPropertyOrder(4)] IReadOnlyList<PatchOutcome>? Patches,
    [property: JsonPropertyName("sourceSha256"), JsonPropertyOrder(5)] string? SourceSha256,
    [property: JsonPropertyName("outputSha256"), JsonPropertyOrder(6)] string? OutputSha256,
    [property: JsonPropertyName("ilValid"), JsonPropertyOrder(7)] bool IlValid,
    [property: JsonPropertyName("patcherSha256"), JsonPropertyOrder(8)] string? PatcherSha256,
    [property: JsonPropertyName("problem"), JsonPropertyOrder(9)] string? Problem)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
