// FILE: launcher/Core/Shapes/PackedVector.cs
// WHAT: One packed bit vector of a compressed Unity 4 Mesh: the number of items, the range and start of float vectors (0 for integer vectors), the packed bytes and the bits per item.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
namespace EEH.Core.Shapes;

public sealed record PackedVector(long ItemCount, float Range, float Start, byte[] Data, int BitSize)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
