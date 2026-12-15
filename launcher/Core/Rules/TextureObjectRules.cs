// FILE: launcher/Core/Rules/TextureObjectRules.cs
// WHAT: The Texture2D layout of Unity 4.6.3f1 (class 28) read from one object's bytes: name, width, height, complete image size, texture format, mip map, readable flags, image count, dimension, texture settings, lightmap format, colour space and the image data. Proven against UnityPy on every texture of the game (DECISIONS.md, 2026-12-14).
// ROLE: Rules
// TALKS TO: launcher/Core/Rules/UnityFieldReader.cs, launcher/Core/Shapes/TextureObject.cs
// EDIT HERE: the field order is Read; it holds for Unity 4.6 only (no type trees are read).

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class TextureObjectRules
{
    public const int ClassId = 28;
    private const int TextureSettingsBytes = 16;     // filter mode, aniso level, mip bias, wrap mode

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // One Texture2D's bytes -> its fields; throws FormatException when the bytes do not hold them.
    public static TextureObject Read(byte[] body) => Read(body, out _);

    internal static TextureObject Read(byte[] body, out int imageOffset)
    {
        var reader = new UnityFieldReader(body);
        string name = reader.String();
        int width = reader.Int();
        int height = reader.Int();
        reader.Int();
        int format = reader.Int();
        bool mipMap = reader.Bool();
        reader.Bool();
        reader.Bool();
        reader.Align();
        int imageCount = reader.Int();
        reader.Int();
        reader.Skip(TextureSettingsBytes);
        reader.Int();
        reader.Int();
        byte[] imageData = reader.Bytes();
        imageOffset = reader.Position - imageData.Length;
        return new TextureObject(name, width, height, format, mipMap, imageCount, imageData);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/AssetReadActions.cs)
}
