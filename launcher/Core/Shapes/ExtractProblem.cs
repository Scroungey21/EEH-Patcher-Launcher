// FILE: launcher/Core/Shapes/ExtractProblem.cs
// WHAT: One thing extract could not write, or chose not to: the asset file, the object's path id, name and kind (all absent for a whole unreadable file), and one plain sentence saying why.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/AssetKind.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

public sealed record ExtractProblem(
    [property: JsonPropertyName("source")] string Source,
    [property: JsonPropertyName("pathId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? PathId,
    [property: JsonPropertyName("name"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Name,
    [property: JsonPropertyName("kind"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AssetKind? Kind,
    [property: JsonPropertyName("reason")] string Reason)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
