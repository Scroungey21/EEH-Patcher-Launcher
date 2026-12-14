// FILE: launcher/Core/Shapes/Profile.cs
// WHAT: One profile (BUILD_PROMPT 5.3, 7.3), the record in <data folder>\profiles\<id>\profile.json: id, name, when it was made, its mod set in load order, its flag set, its display options and ReShade. Its save slot is not in here (see launcher/ARCHITECTURE.md, Phase 3 profile store).
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/ProfileMod.cs, launcher/Core/Shapes/ProfileDisplay.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Id is the folder name under profiles\ (ProfileRules.NewId: "profile-yyyyMMdd-HHmmss[-n]"; the first profile adopted from the live save gets one too),
// never shown. Name is what the user sees ("Main" for the adopted one). Mods is empty until Phase 6. Flags (Phase 5, BUILD_PROMPT 7.7) holds every
// catalogue key once the launcher wrote it; an empty map is a profile from before Phase 5 and means every switch on (launcher/DECISIONS.md, Phase 5).
// Display and Reshade are the [DEFAULT]s logged in launcher/DECISIONS.md (1920 x 1080 fullscreen; ReShade on for the adopted Main). Reshade is the
// profile's wish: true or false only once the user chose it (or the launcher installed ReShade for it), and then Play renames an installed ReShade's DLL
// to match it; null (a new profile and Faithful since 2026-12-13, when ReShade became an optional add-on) leaves whatever ReShade the folder holds as
// it is found, so a ReShade the user installed is never switched off by a default. Play never installs one.
// Unknown keys are refused on reading.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record Profile(
    [property: JsonPropertyName("id"), JsonPropertyOrder(1)] string Id,
    [property: JsonPropertyName("name"), JsonPropertyOrder(2)] string Name,
    [property: JsonPropertyName("created"), JsonPropertyOrder(3)] DateTimeOffset Created,
    [property: JsonPropertyName("mods"), JsonPropertyOrder(4)] IReadOnlyList<ProfileMod> Mods,
    [property: JsonPropertyName("flags"), JsonPropertyOrder(5)] IReadOnlyDictionary<string, bool> Flags,
    [property: JsonPropertyName("display"), JsonPropertyOrder(6)] ProfileDisplay Display,
    [property: JsonPropertyName("reshade"), JsonPropertyOrder(7)] bool? Reshade)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
