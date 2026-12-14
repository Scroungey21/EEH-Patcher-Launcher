// FILE: launcher/Core/Shapes/AssetKind.cs
// WHAT: The five kinds of game asset that extract writes (BUILD_PROMPT 5.6), each with its JSON wire word: textures (Texture2D as PNG), audio (AudioClip as stored), models (Mesh as OBJ), text (TextAsset as stored) and fonts (Font data as stored).
// ROLE: Shapes
// TALKS TO: nothing
// EDIT HERE: the order of the members is the order extract works in and the order of the result's counts.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// The converter on the enum makes every serializer with default options write the wire word, also as a dictionary key.
[JsonConverter(typeof(JsonStringEnumConverter<AssetKind>))]
public enum AssetKind
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    [JsonStringEnumMemberName("textures")]
    Textures,

    [JsonStringEnumMemberName("audio")]
    Audio,

    [JsonStringEnumMemberName("models")]
    Models,

    [JsonStringEnumMemberName("text")]
    Text,

    [JsonStringEnumMemberName("fonts")]
    Fonts,
}
