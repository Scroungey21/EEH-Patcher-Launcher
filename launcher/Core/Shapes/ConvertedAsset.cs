// FILE: launcher/Core/Shapes/ConvertedAsset.cs
// WHAT: One game object turned into the bytes of its output file: the bytes, the extension, its format (texture format name or audio type, when it has one) and size in pixels (textures); or, instead, the sentence that says why it was not converted, and whether that is because the object is empty (skipped, not failed).
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
namespace EEH.Core.Shapes;

public sealed record ConvertedAsset(byte[]? Bytes, string Extension, string? Format, int? Width, int? Height, string? Problem, bool Empty, int? Vertices = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
