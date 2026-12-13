// FILE: launcher/Core/Shapes/ModValidation.cs
// WHAT: The outcome of checking one eeh-mod.json: the manifest when it has no problem, and every problem found (unknown keys, bad values, il-patch).
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/ModManifest.cs, launcher/Core/Shapes/ModProblem.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Manifest is null whenever Problems is not empty. Problems keep the order they were found in (the file first, then key by key).
public sealed record ModValidation(
    [property: JsonPropertyName("manifest"), JsonPropertyOrder(1)] ModManifest? Manifest,
    [property: JsonPropertyName("problems"), JsonPropertyOrder(2)] IReadOnlyList<ModProblem> Problems)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
