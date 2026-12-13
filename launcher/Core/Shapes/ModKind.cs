// FILE: launcher/Core/Shapes/ModKind.cs
// WHAT: What a mod changes (BUILD_PROMPT 7.2 "kind"): textures, assets, a ReShade preset, config files, or code (il-patch, refused: code mods are not supported yet).
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// The kind decides where a mod may write (launcher/Core/Rules/ModPathRules.cs). il-patch is read so it can be refused with its own sentence
// (MOD_UNSUPPORTED, the user's decision of 2026-12-12); no il-patch mod is ever installed.
[JsonConverter(typeof(JsonStringEnumConverter<ModKind>))]
public enum ModKind
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    // Texture containers: epic_Data/resources.assets, epic_Data/sharedassets<N>.assets, epic_Data/level<N>.
    [JsonStringEnumMemberName("textures")]
    Textures,

    // Any file under epic_Data/ that the deny list allows.
    [JsonStringEnumMemberName("assets")]
    Assets,

    // ReShadePreset.ini and reshade-shaders/**.
    [JsonStringEnumMemberName("reshade-preset")]
    ReshadePreset,

    // epic_Data/StreamingAssets/**.
    [JsonStringEnumMemberName("config")]
    Config,

    // A change to the game's code through a patcher plug-in; refused.
    [JsonStringEnumMemberName("il-patch")]
    IlPatch,
}
