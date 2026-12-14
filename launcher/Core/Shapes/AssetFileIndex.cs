// FILE: launcher/Core/Shapes/AssetFileIndex.cs
// WHAT: The index of one Unity 4 serialized file (format 9): its file name, the Unity version and target platform it names, and its objects in file order.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/UnityObjectEntry.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
namespace EEH.Core.Shapes;

// Name is the file name only (for example "sharedassets0.assets"); Platform is Unity's BuildTarget number (5 is StandaloneWindows).
public sealed record AssetFileIndex(string Name, string UnityVersion, int Platform, IReadOnlyList<UnityObjectEntry> Objects)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
