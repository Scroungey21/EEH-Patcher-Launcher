// FILE: launcher/Core/Rules/FontObjectRules.cs
// WHAT: The Font layout of Unity 4.6.3f1 (class 128) read from one object's bytes up to and including m_FontData (name, ASCII start offset, kerning, line spacing, character spacing and padding, convert case, default material, character rects, texture, kerning values, pixel scale, font data), and the extension of the font bytes: .ttf for TrueType, .otf for OpenType, else .font.
// ROLE: Rules
// TALKS TO: launcher/Core/Rules/UnityFieldReader.cs, launcher/Core/Shapes/FontObject.cs
// EDIT HERE: the field order is Read; the fields after m_FontData are not walked (nothing the launcher needs is there).

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class FontObjectRules
{
    public const int ClassId = 128;
    private const int PointerBytes = 8;              // a PPtr: file id and path id
    private const int RectangleBytes = 16;           // four floats
    private const int KerningValueBytes = 8;         // a pair of shorts and a float
    private const int CharacterRectMinimumBytes = 4 + (2 * RectangleBytes) + 4 + 4;
    private static readonly byte[] TrueTypeSignature = [0x00, 0x01, 0x00, 0x00];

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // One Font's bytes -> its name and font data; throws FormatException when the bytes do not hold them.
    public static FontObject Read(byte[] body)
    {
        var reader = new UnityFieldReader(body);
        string name = reader.String();
        reader.Int();
        reader.Float();
        reader.Float();
        reader.Int();
        reader.Int();
        reader.Int();
        reader.Skip(PointerBytes);
        SkipCharacterRects(reader);
        reader.Skip(PointerBytes);
        reader.Skip((long)reader.Count(KerningValueBytes) * KerningValueBytes);
        reader.Float();
        reader.Align();
        byte[] data = reader.Bytes();
        return new FontObject(name, data);
    }

    // Each rect: index, uv rectangle, vertex rectangle, width, flipped (aligned after).
    private static void SkipCharacterRects(UnityFieldReader reader)
    {
        int count = reader.Count(CharacterRectMinimumBytes);
        for (int rect = 0; rect < count; rect++)
        {
            reader.Int();
            reader.Skip(2 * RectangleBytes);
            reader.Float();
            reader.Bool();
            reader.Align();
        }
    }

    // ".ttf" for 00 01 00 00 or "true", ".otf" for "OTTO", else ".font".
    public static string Extension(ReadOnlySpan<byte> data)
    {
        if (data.StartsWith(TrueTypeSignature) || data.StartsWith("true"u8))
        {
            return ".ttf";
        }
        return data.StartsWith("OTTO"u8) ? ".otf" : ".font";
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/AssetExtractActions.cs and launcher/Core/Actions/ArtExtractActions.cs)
}
