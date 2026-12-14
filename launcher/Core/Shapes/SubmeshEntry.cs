// FILE: launcher/Core/Shapes/SubmeshEntry.cs
// WHAT: One sub-mesh of a Unity 4 Mesh: where its indices start in the index buffer (in bytes), how many there are and its topology (0 triangles).
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
namespace EEH.Core.Shapes;

public sealed record SubmeshEntry(long FirstByte, long IndexCount, int Topology)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
