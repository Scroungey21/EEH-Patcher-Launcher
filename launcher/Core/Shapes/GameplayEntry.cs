// FILE: launcher/Core/Shapes/GameplayEntry.cs
// WHAT: One row of the Gameplay panel's "Gameplay changes" or "Comfort" list (BUILD_PROMPT 5.5): a patch from patch_classes.json with a plain title and whether it is on and locked.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Patch is the patch name (the flag name of BUILD_PROMPT 7.7). Class is gameplay_modification or qol. Title is the plain sentence the concept shows
// ("Companions get 60% experience"); a patch with no written title shows its name. Locked true means the patch is built into the DLL today (toggle
// false, ISS-005): shown "Locked on", never switchable. On is the profile's flag, or true for a locked row.
public sealed record GameplayEntry(
    [property: JsonPropertyName("patch"), JsonPropertyOrder(1)] string Patch,
    [property: JsonPropertyName("class"), JsonPropertyOrder(2)] string Class,
    [property: JsonPropertyName("title"), JsonPropertyOrder(3)] string Title,
    [property: JsonPropertyName("on"), JsonPropertyOrder(4)] bool On,
    [property: JsonPropertyName("locked"), JsonPropertyOrder(5)] bool Locked,
    [property: JsonPropertyName("why"), JsonPropertyOrder(6)] string? Why)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
