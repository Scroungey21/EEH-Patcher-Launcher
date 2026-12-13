// FILE: launcher/Core/Shapes/RepositorySetting.cs
// WHAT: One repository index the user added in Mods > Browse (settings.json "repositories"): its address and the name its index gave, if any.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// No repository is configured by default. Address passed launcher/Core/Rules/RepositoryRules.cs AddressProblem when it was added. Unknown keys refused.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RepositorySetting(
    [property: JsonPropertyName("address"), JsonPropertyOrder(1)] string Address,
    [property: JsonPropertyName("name"), JsonPropertyOrder(2), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Name = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
