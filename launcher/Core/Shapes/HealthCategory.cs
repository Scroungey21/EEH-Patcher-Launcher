// FILE: launcher/Core/Shapes/HealthCategory.cs
// WHAT: The benchmark score, weight and label for one category.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

public sealed record HealthCategory(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("score")] decimal Score,
    [property: JsonPropertyName("weight")] decimal Weight)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none)

    // ===== 3. RUN: what executes when this file is used =====
    // (none)
}
