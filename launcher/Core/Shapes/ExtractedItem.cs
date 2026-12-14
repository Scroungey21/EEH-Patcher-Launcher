// FILE: launcher/Core/Shapes/ExtractedItem.cs
// WHAT: One row of an extraction's manifest (eeh-extract.json): the kind, the file's path relative to the output folder (forward slashes), the asset file and path id it came from, the object's name, its format (texture format or audio type, when it has one), its size in pixels (textures), and the written file's size and SHA-256.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/AssetKind.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// The SHA-256 is what the "replace" policy trusts: a file whose bytes still have it was written by the launcher and not changed since.
public sealed record ExtractedItem(
    [property: JsonPropertyName("kind")] AssetKind Kind,
    [property: JsonPropertyName("path")] string RelativePath,
    [property: JsonPropertyName("source")] string Source,
    [property: JsonPropertyName("pathId")] long PathId,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("format"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Format,
    [property: JsonPropertyName("width"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Width,
    [property: JsonPropertyName("height"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Height,
    [property: JsonPropertyName("size")] long Size,
    [property: JsonPropertyName("sha256")] string Sha256,
    [property: JsonPropertyName("vertices"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Vertices = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
