// FILE: launcher/Core/Shapes/ModClass.cs
// WHAT: A mod's class in BUILD_PROMPT 5.5 terms (7.2 "class"): an optional enhancement, a comfort change (qol) or a gameplay change; a gameplay change makes the profile Custom.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Required in eeh-mod.json, no default. "Faithful means none" (the user, 2026-12-12): an enabled gameplay_modification mod makes the profile's mode
// Custom, and choosing Faithful switches those mods off; the other two classes stay allowed in Faithful.
[JsonConverter(typeof(JsonStringEnumConverter<ModClass>))]
public enum ModClass
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    // Shown as "Enhancement" (textures, presets).
    [JsonStringEnumMemberName("optional_enhancement")]
    OptionalEnhancement,

    // Shown as "Comfort".
    [JsonStringEnumMemberName("qol")]
    Comfort,

    // Shown as "Gameplay change".
    [JsonStringEnumMemberName("gameplay_modification")]
    GameplayModification,
}
