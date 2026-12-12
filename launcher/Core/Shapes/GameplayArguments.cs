// FILE: launcher/Core/Shapes/GameplayArguments.cs
// WHAT: The --json-args of gameplay-set (Phase 5, BUILD_PROMPT 5.5 and 7.7): the game folder, which profile (the active one when left out), and either one switch (key and on) or a mode (faithful or custom).
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Exactly one of {key with on} or {mode} (INVALID_ARGUMENT otherwise). Key must be in the shipped switch catalogue. Mode "faithful" turns every gameplay
// modification off and leaves comfort as it is; "custom" turns every gameplay modification on (launcher/DECISIONS.md, Phase 5). Only the profile's
// flags change (its save never does). Unknown keys are refused (INVALID_ARGUMENT).
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record GameplayArguments(
    [property: JsonPropertyName("path")] string? Path = null,
    [property: JsonPropertyName("profile")] string? ProfileId = null,
    [property: JsonPropertyName("key")] string? Key = null,
    [property: JsonPropertyName("on")] bool? On = null,
    [property: JsonPropertyName("mode")] string? Mode = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
