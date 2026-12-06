// FILE: launcher/Core/Shapes/ArtSource.cs
// WHAT: Which textures extract-art used (BUILD_PROMPT 4.4 [DEFAULT]): the AI-upscaled PNG exports when present, otherwise the original textures decoded from epic_Data.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

[JsonConverter(typeof(JsonStringEnumConverter<ArtSource>))]
public enum ArtSource
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    [JsonStringEnumMemberName("upscaled")]
    Upscaled,

    [JsonStringEnumMemberName("original")]
    Original,
}
