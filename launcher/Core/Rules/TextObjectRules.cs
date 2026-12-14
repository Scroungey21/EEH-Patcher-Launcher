// FILE: launcher/Core/Rules/TextObjectRules.cs
// WHAT: The TextAsset layout of Unity 4.6.3f1 (class 49) read from one object's bytes (name, script bytes, path name), and the extension its bytes are written with: .txt for valid UTF-8 without a NUL byte, else .bytes. The bytes are always written exactly as stored.
// ROLE: Rules
// TALKS TO: launcher/Core/Rules/UnityFieldReader.cs, launcher/Core/Shapes/TextObject.cs
// EDIT HERE: the extension choice is Extension; the field order is Read.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class TextObjectRules
{
    public const int ClassId = 49;
    private const string TextExtension = ".txt";
    private const string BinaryExtension = ".bytes";
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // One TextAsset's bytes -> its fields; throws FormatException when the bytes do not hold them.
    public static TextObject Read(byte[] body)
    {
        var reader = new UnityFieldReader(body);
        string name = reader.String();
        byte[] script = reader.Bytes();
        reader.Align();
        string pathName = reader.String();
        return new TextObject(name, script, pathName);
    }

    // ".txt" when the bytes are valid UTF-8 with no NUL byte, else ".bytes".
    public static string Extension(byte[] script)
    {
        if (Array.IndexOf(script, (byte)0) >= 0)
        {
            return BinaryExtension;
        }
        try
        {
            StrictUtf8.GetCharCount(script);
            return TextExtension;
        }
        catch (DecoderFallbackException)
        {
            return BinaryExtension;
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/AssetExtractActions.cs)
}
