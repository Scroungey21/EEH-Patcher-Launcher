// FILE: launcher/Core/Shapes/FontObject.cs
// WHAT: One Font as Unity 4.6 stores it, read up to its font data: name and the TrueType or OpenType bytes exactly as stored (empty for a font without data).
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
namespace EEH.Core.Shapes;

public sealed record FontObject(string Name, byte[] Data)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
