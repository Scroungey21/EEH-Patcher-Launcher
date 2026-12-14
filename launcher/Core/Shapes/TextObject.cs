// FILE: launcher/Core/Shapes/TextObject.cs
// WHAT: One TextAsset as Unity 4.6 stores it: name, the script bytes exactly as stored, and its path name.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
namespace EEH.Core.Shapes;

public sealed record TextObject(string Name, byte[] Script, string PathName)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
