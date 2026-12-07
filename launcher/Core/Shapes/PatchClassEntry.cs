// FILE: launcher/Core/Shapes/PatchClassEntry.cs
// WHAT: One entry of restoration/data/patch_classes.json (BUILD_PROMPT 2, 5.5): the class of one patch, why it exists, and whether it can be switched.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// The file maps patch name -> entry and also holds a "_comment" string, so it is read entry by entry (objects only). Class is one of
// offline_adaptation, restoration, qol, gameplay_modification, diagnostic (as of 2026-12-07). Toggle is absent on most entries (read as not
// switchable). Review is a note for the maintainers, never shown. Unknown keys are allowed: the file belongs to restoration/, not to the launcher.
public sealed record PatchClassEntry(
    [property: JsonPropertyName("class"), JsonPropertyOrder(1)] string Class,
    [property: JsonPropertyName("why"), JsonPropertyOrder(2)] string? Why = null,
    [property: JsonPropertyName("toggle"), JsonPropertyOrder(3)] bool? Toggle = null,
    [property: JsonPropertyName("review"), JsonPropertyOrder(4)] string? Review = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
