// FILE: launcher/Core/Shapes/GameplayEntry.cs
// WHAT: One row of the Gameplay panel's "Gameplay changes" or "Comfort" list (BUILD_PROMPT 5.5): a runtime switch of the shipped catalogue (Phase 5; patch_classes.json without one) with a plain title and whether it is on and locked.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Patch is the flag key of BUILD_PROMPT 7.7 (a patch name, or one of the two helper switches GrantAreaClearPotions and SwapResourcesForPackage).
// Class is gameplay_modification or qol. Title is the plain sentence the concept shows ("Companions get 60% experience"); a key with no written title
// shows its name. Locked true means the game folder's patch cannot switch it (no catalogue, or a patch this launcher's patcher did not make): shown
// "Locked on". On is the profile's flag, or true for a locked row. Why is patch_classes.json's reason, when the install has one.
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
