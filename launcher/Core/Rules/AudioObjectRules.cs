// FILE: launcher/Core/Rules/AudioObjectRules.cs
// WHAT: The AudioClip layout of Unity 4.6.3f1 (class 83) read from one object's bytes (name, format, FMOD sound type, 3D, hardware, stream mode, the audio bytes stored inline), and the file extension its bytes are written with: the bytes' own signature first (OggS, RIFF, ID3 or an MPEG frame, FORM), else the sound type, else .audio.
// ROLE: Rules
// TALKS TO: launcher/Core/Rules/UnityFieldReader.cs, launcher/Core/Shapes/AudioObject.cs
// EDIT HERE: TypeExtensions maps FMOD sound types to extensions; the field order is Read.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class AudioObjectRules
{
    public const int ClassId = 83;
    private const string FallbackExtension = ".audio";

    // FMOD_SOUND_TYPE as Unity 4 stores it in m_Type.
    private static readonly IReadOnlyDictionary<int, string> TypeExtensions = new Dictionary<int, string>
    {
        [2] = ".aiff", [10] = ".it", [12] = ".mod", [13] = ".mp3", [14] = ".ogg", [17] = ".s3m", [20] = ".wav", [21] = ".xm",
    };

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // One AudioClip's bytes -> its fields; throws FormatException when the bytes do not hold them.
    public static AudioObject Read(byte[] body)
    {
        var reader = new UnityFieldReader(body);
        string name = reader.String();
        reader.Int();
        int soundType = reader.Int();
        reader.Bool();
        reader.Bool();
        reader.Align();
        int stream = reader.Int();
        byte[] data = reader.Bytes();
        return new AudioObject(name, soundType, stream, data);
    }

    // ".ogg", ".wav", ...: the signature of the data decides when it has one, so a clip is never written with a wrong extension.
    public static string Extension(int soundType, ReadOnlySpan<byte> data)
    {
        if (data.StartsWith("OggS"u8))
        {
            return ".ogg";
        }
        if (data.StartsWith("RIFF"u8))
        {
            return ".wav";
        }
        if (data.StartsWith("ID3"u8) || (data.Length >= 2 && data[0] == 0xFF && (data[1] & 0xE0) == 0xE0))
        {
            return ".mp3";
        }
        if (data.StartsWith("FORM"u8))
        {
            return ".aiff";
        }
        return TypeExtensions.TryGetValue(soundType, out string? extension) ? extension : FallbackExtension;
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/AssetExtractActions.cs)
}
