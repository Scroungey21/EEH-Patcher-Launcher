// FILE: launcher/Core/Shapes/FlagFileArguments.cs
// WHAT: The --json-args of flag-file (Phase 5): whose eeh_flags.json content to print, a profile's (by id) or a preset's (custom, faithful, faithful-gameplay, qol-off); read only.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Exactly one of ProfileId or Preset (INVALID_ARGUMENT otherwise). The presets are launcher/Core/Rules/FlagFileRules.cs Preset: custom (every switch on,
// Main's map), faithful (every switch off, the seeded Faithful profile's map), faithful-gameplay (gameplay off, comfort on: BUILD_PROMPT 7.7's
// Faithful with the comfort switches of Custom, the harness's faithful_flags scenario), qol-off (gameplay on, comfort off). Unknown keys are refused.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FlagFileArguments(
    [property: JsonPropertyName("profile")] string? ProfileId = null,
    [property: JsonPropertyName("preset")] string? Preset = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
