// FILE: launcher/Core/Shapes/ModSource.cs
// WHAT: The source of an installed mod in its store.json: ZIP or repository, the ZIP's file name and SHA-256, and the repository index address for a download.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/ModSourceKind.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// FileName is the bare name (no folder), so the record never names a user path. Repository is null for a ZIP install. Unknown keys are refused.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ModSource(
    [property: JsonPropertyName("kind"), JsonPropertyOrder(1)] ModSourceKind Kind,
    [property: JsonPropertyName("fileName"), JsonPropertyOrder(2)] string FileName,
    [property: JsonPropertyName("zipSha256"), JsonPropertyOrder(3)] string ZipSha256,
    [property: JsonPropertyName("repository"), JsonPropertyOrder(4), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Repository = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
