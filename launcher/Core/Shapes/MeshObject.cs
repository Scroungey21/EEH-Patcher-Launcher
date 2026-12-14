// FILE: launcher/Core/Shapes/MeshObject.cs
// WHAT: One Mesh as Unity 4.6 stores it, as far as the OBJ export needs: name, sub-meshes, the 16-bit index buffer, the vertex data (vertex count, channels, streams, bytes) and the compressed mesh's packed vectors (vertices, UV, bind poses, normals, tangents, weights, normal signs, tangent signs, bone indices, triangles, colours, in that order).
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/SubmeshEntry.cs, launcher/Core/Shapes/VertexChannel.cs, launcher/Core/Shapes/VertexStream.cs, launcher/Core/Shapes/PackedVector.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
namespace EEH.Core.Shapes;

public sealed record MeshObject(
    string Name,
    IReadOnlyList<SubmeshEntry> Submeshes,
    byte[] IndexBuffer,
    int VertexCount,
    IReadOnlyList<VertexChannel> Channels,
    IReadOnlyList<VertexStream> Streams,
    byte[] VertexData,
    IReadOnlyList<PackedVector> Compressed)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
