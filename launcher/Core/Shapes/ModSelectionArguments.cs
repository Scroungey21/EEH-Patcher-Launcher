// FILE: launcher/Core/Shapes/ModSelectionArguments.cs
// WHAT: The --json-args of mod-set (Phase 6, BUILD_PROMPT 5.4): the profile (else the active one) and its whole mods list in load order, each id with enabled.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/ProfileMod.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Unknown keys are refused (INVALID_ARGUMENT); mods is required (an empty list switches every mod off).
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ModSelectionArguments(
    [property: JsonPropertyName("profile")] string? ProfileId = null,
    [property: JsonPropertyName("mods")] IReadOnlyList<ProfileMod>? Mods = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
