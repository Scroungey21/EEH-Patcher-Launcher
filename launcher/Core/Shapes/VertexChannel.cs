// FILE: launcher/Core/Shapes/VertexChannel.cs
// WHAT: One vertex channel of a Unity 4 Mesh's vertex data (channel 0 position, 1 normal, 2 colour, 3 first UV, 4 second UV, 5 tangent): its stream, its byte offset in a vertex, its format (0 float, 1 half float, 2 colour bytes) and its dimension.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
namespace EEH.Core.Shapes;

public sealed record VertexChannel(int Stream, int Offset, int Format, int Dimension)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
