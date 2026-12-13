// FILE: launcher/Core/Shapes/ModBadge.cs
// WHAT: One badge on a Mods row: its kind, the words shown ("Overrides Demo tint (red)", "Needs Demo base ^1.2.0", "Not installed"), and the other mod's id when there is one.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/ModBadgeKind.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Built by launcher/Core/Rules/ModOrderRules.cs; the screen shows Text as it is and never recomputes it.
public sealed record ModBadge(
    [property: JsonPropertyName("kind"), JsonPropertyOrder(1)] ModBadgeKind Kind,
    [property: JsonPropertyName("text"), JsonPropertyOrder(2)] string Text,
    [property: JsonPropertyName("otherId"), JsonPropertyOrder(3), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? OtherId = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
