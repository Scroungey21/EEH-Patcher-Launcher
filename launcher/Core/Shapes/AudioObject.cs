// FILE: launcher/Core/Shapes/AudioObject.cs
// WHAT: One AudioClip as Unity 4.6 stores it: name, the FMOD sound type number (14 Ogg Vorbis, 20 WAV, ...), the stream mode and the audio bytes exactly as stored.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
namespace EEH.Core.Shapes;

public sealed record AudioObject(string Name, int SoundType, int Stream, byte[] Data)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
