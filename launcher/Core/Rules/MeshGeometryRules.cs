// FILE: launcher/Core/Rules/MeshGeometryRules.cs
// WHAT: Decodes a Unity 4 Mesh into positions, normals, first UVs and per-sub-mesh triangles the way UnityPy 1.25.4's MeshHandler does: the vertex data's channels first (float or half float, per stream), then the compressed mesh's packed vectors where they hold items (vertices, UVs, normals with z rebuilt from the sign vector, triangles), then the 16-bit or unpacked index list cut per sub-mesh. Limits and broken data give one plain sentence.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/MeshObject.cs, launcher/Core/Shapes/MeshGeometry.cs, launcher/Core/Shapes/VertexChannel.cs, launcher/Core/Shapes/VertexStream.cs, launcher/Core/Shapes/SubmeshEntry.cs, launcher/Core/Rules/CompressedMeshRules.cs
// EDIT HERE: the channel numbers and packed-vector positions are the constants in SETUP (Unity 4 numbering); MaximumVertices and MaximumIndices are the limits.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Buffers.Binary;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class MeshGeometryRules
{
    public const int MaximumVertices = 4_000_000;
    public const int MaximumIndices = 12_000_000;
    private const int PositionChannel = 0;
    private const int NormalChannel = 1;
    private const int FirstUvChannel = 3;
    private const int PackedVertices = 0;
    private const string TooLarge = "has {0} vertices and {1} indices, more than the launcher converts ({2} and {3} at most).";
    private const string NotTriangles = "uses sub-mesh topology {0}; only triangle meshes are converted.";
    private const string BadIndices = "has sub-mesh indices outside its index list or its vertices.";
    public const string NoVertices = "has no vertices.";
    private const string Unreadable = "cannot be read: {0}";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The geometry, or the sentence (it follows the mesh's name) that says why the mesh is not converted.
    public static (MeshGeometry? Geometry, string? Problem) Decode(MeshObject mesh)
    {
        try
        {
            if (mesh.VertexCount > MaximumVertices || mesh.IndexBuffer.Length / 2 > MaximumIndices || mesh.Compressed[PackedVertices].ItemCount / 3 > MaximumVertices)
            {
                return (null, string.Format(TooLarge, mesh.VertexCount, mesh.IndexBuffer.Length / 2, MaximumVertices, MaximumIndices));
            }
            (double[]? positions, double[]? normals, double[]? uvs) = FromVertexData(mesh);
            (positions, normals, uvs, long[]? packedIndices) = CompressedMeshRules.Apply(mesh, positions, normals, uvs);
            if (positions is null || positions.Length == 0)
            {
                return (null, NoVertices);
            }
            long[] indices = packedIndices ?? SixteenBitIndices(mesh.IndexBuffer);
            (List<int[]>? triangles, string? problem) = Triangles(mesh.Submeshes, indices, positions.Length / 3);
            return triangles is null ? (null, problem) : (new MeshGeometry(positions, NonEmpty(normals), NonEmpty(uvs), triangles), null);
        }
        catch (FormatException problem)
        {
            return (null, string.Format(Unreadable, problem.Message));
        }
    }

    private static double[]? NonEmpty(double[]? values) => values is { Length: > 0 } ? values : null;

    // Positions, normals and first UVs from the vertex streams (each null when its channel is absent); all null when the mesh keeps no vertex data.
    private static (double[]? Positions, double[]? Normals, double[]? Uvs) FromVertexData(MeshObject mesh)
    {
        if (mesh.VertexCount == 0 || mesh.VertexData.Length == 0)
        {
            return (null, null, null);
        }
        return (Channel(mesh, PositionChannel, 3), Channel(mesh, NormalChannel, 3), Channel(mesh, FirstUvChannel, 2));
    }

    // The first `keep` components of one channel for every vertex, or null when the channel is absent or its stream does not hold it.
    private static double[]? Channel(MeshObject mesh, int channel, int keep)
    {
        if (channel >= mesh.Channels.Count || mesh.Channels[channel].Dimension == 0)
        {
            return null;
        }
        VertexChannel info = mesh.Channels[channel];
        if (info.Stream >= mesh.Streams.Count || ((mesh.Streams[info.Stream].ChannelMask >> channel) & 1) == 0)
        {
            return null;
        }
        int dimension = info.Dimension & 0xF;
        int size = info.Format switch { 0 => 4, 1 => 2, _ => throw new FormatException($"vertex channel {channel} uses format {info.Format}, which is not converted") };
        if (dimension < keep)
        {
            throw new FormatException($"vertex channel {channel} has {dimension} values a vertex, {keep} are needed");
        }
        VertexStream stream = mesh.Streams[info.Stream];
        return ReadChannel(mesh.VertexData, stream.Offset + info.Offset, stream.Stride, mesh.VertexCount, size, keep);
    }

    private static double[] ReadChannel(byte[] data, long first, int stride, int vertexCount, int size, int keep)
    {
        long last = first + ((long)(vertexCount - 1) * stride) + (keep * size);
        if (first < 0 || last > data.Length)
        {
            throw new FormatException("the vertex data is shorter than its streams say");
        }
        var values = new double[(long)vertexCount * keep];
        for (int vertex = 0; vertex < vertexCount; vertex++)
        {
            for (int component = 0; component < keep; component++)
            {
                ReadOnlySpan<byte> at = data.AsSpan((int)(first + ((long)vertex * stride) + (component * size)), size);
                values[(vertex * keep) + component] = size == 4 ? BinaryPrimitives.ReadSingleLittleEndian(at) : (double)BinaryPrimitives.ReadHalfLittleEndian(at);
            }
        }
        return values;
    }

    private static long[] SixteenBitIndices(byte[] buffer)
    {
        var indices = new long[buffer.Length / 2];
        for (int index = 0; index < indices.Length; index++)
        {
            indices[index] = BinaryPrimitives.ReadUInt16LittleEndian(buffer.AsSpan(index * 2, 2));
        }
        return indices;
    }

    // Each sub-mesh's triangles (three indices each) from its slice of the index list, which starts at first byte / 2; refused when a slice or an index
    // lies outside, the count is not whole triangles, or the topology is not triangles (every sub-mesh of this game is).
    private static (List<int[]>? Triangles, string? Problem) Triangles(IReadOnlyList<SubmeshEntry> submeshes, long[] indices, int vertexCount)
    {
        var all = new List<int[]>(submeshes.Count);
        foreach (SubmeshEntry submesh in submeshes)
        {
            if (submesh.Topology != 0 && submesh.IndexCount > 0)
            {
                return (null, string.Format(NotTriangles, submesh.Topology));
            }
            long first = submesh.FirstByte / 2;
            if (submesh.IndexCount % 3 != 0 || first + submesh.IndexCount > indices.Length)
            {
                return (null, BadIndices);
            }
            int[] triangles = indices.AsSpan((int)first, (int)submesh.IndexCount).ToArray().Select(index => (int)index).ToArray();
            if (triangles.Any(index => index >= vertexCount))
            {
                return (null, BadIndices);
            }
            all.Add(triangles);
        }
        return (all, null);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/AssetExtractActions.cs)
}
