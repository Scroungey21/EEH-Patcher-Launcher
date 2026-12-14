// FILE: launcher/Core/Shapes/TextureObject.cs
// WHAT: One Texture2D as Unity 4.6 stores it: name, size, Unity TextureFormat number, mip and image counts, and the raw image data (level 0 first, bottom row first).
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
namespace EEH.Core.Shapes;

public sealed record TextureObject(string Name, int Width, int Height, int Format, bool MipMap, int ImageCount, byte[] ImageData)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
