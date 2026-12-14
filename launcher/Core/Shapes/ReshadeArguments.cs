// FILE: launcher/Core/Shapes/ReshadeArguments.cs
// WHAT: The --json-args of reshade-status, reshade-install, reshade-update, reshade-remove and reshade-adopt (2026-12-13): the game folder, and confirm (install, update, adopt) or check (status).
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Unknown keys are refused (INVALID_ARGUMENT). Confirm false (the default) answers the preview (sources, size limits, the notices) and contacts
// nothing; confirm true downloads. Check true makes reshade-status read the newest release now (the network); false reads only the cached one.
// Remove ignores both (it never downloads).
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReshadeArguments(
    [property: JsonPropertyName("path")] string? Path = null,
    [property: JsonPropertyName("confirm")] bool Confirm = false,
    [property: JsonPropertyName("check")] bool Check = false)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
