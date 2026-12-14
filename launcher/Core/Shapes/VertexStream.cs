// FILE: launcher/Core/Shapes/VertexStream.cs
// WHAT: One vertex stream of a Unity 4 Mesh's vertex data: the mask of the channels it holds, its byte offset in the data and the bytes per vertex (stride).
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
namespace EEH.Core.Shapes;

public sealed record VertexStream(uint ChannelMask, long Offset, int Stride)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
