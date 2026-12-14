// FILE: launcher/Core/Shapes/UnityObjectEntry.cs
// WHAT: One object of a Unity serialized file's index: its path id, its class id (28 Texture2D, 83 AudioClip, 49 TextAsset, 128 Font, 43 Mesh, ...), and where its bytes are (absolute start in the file and size).
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
namespace EEH.Core.Shapes;

public sealed record UnityObjectEntry(long PathId, int ClassId, long Start, long Size)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
