// FILE: launcher/Core/Shapes/RgbaImage.cs
// WHAT: A decoded image in memory: width, height and 8-bit straight (not premultiplied) RGBA pixels, top row first.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
namespace EEH.Core.Shapes;

// Pixels holds Width * Height * 4 bytes in the order R, G, B, A.
public sealed record RgbaImage(int Width, int Height, byte[] Pixels)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
