// FILE: launcher/Core/Shapes/ModEntry.cs
// WHAT: One row of a profile's Mods list (BUILD_PROMPT 5.4): id, name, version, kind, class, platforms, enabled, installed, its 1-based position in load order, its badges and why enabling it would be refused.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/ModKind.cs, launcher/Core/Shapes/ModClass.cs, launcher/Core/Shapes/ModPlatform.cs, launcher/Core/Shapes/ModBadge.cs, launcher/Core/Shapes/ModProblem.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// The rows are the profile's stored entries in order, then installed mods the profile does not list (disabled, oldest install first). A stored id that
// is not installed keeps its row (Installed false, Name the id, Version, Kind and Class null). EnableProblem is the refusal a switch-on would get
// now (null when it would be allowed or the row is already on).
public sealed record ModEntry(
    [property: JsonPropertyName("id"), JsonPropertyOrder(1)] string Id,
    [property: JsonPropertyName("name"), JsonPropertyOrder(2)] string Name,
    [property: JsonPropertyName("version"), JsonPropertyOrder(3)] string? Version,
    [property: JsonPropertyName("kind"), JsonPropertyOrder(4)] ModKind? Kind,
    [property: JsonPropertyName("class"), JsonPropertyOrder(5)] ModClass? Class,
    [property: JsonPropertyName("platforms"), JsonPropertyOrder(6)] IReadOnlyList<ModPlatform> Platforms,
    [property: JsonPropertyName("enabled"), JsonPropertyOrder(7)] bool Enabled,
    [property: JsonPropertyName("installed"), JsonPropertyOrder(8)] bool Installed,
    [property: JsonPropertyName("position"), JsonPropertyOrder(9)] int Position,
    [property: JsonPropertyName("badges"), JsonPropertyOrder(10)] IReadOnlyList<ModBadge> Badges,
    [property: JsonPropertyName("enableProblem"), JsonPropertyOrder(11)] ModProblem? EnableProblem)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
