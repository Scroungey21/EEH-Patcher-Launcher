// FILE: launcher/Core/Rules/MeshObjectRules.cs
// WHAT: The Mesh layout of Unity 4.6.3f1 (class 43) read from one object's bytes: sub-meshes, blend shapes (walked over), bind poses, bone hashes, the compression flags, the 16-bit index buffer, skin (walked over), the vertex data (channels, streams, bytes) and the compressed mesh's eleven packed vectors. Proven to the last byte against UnityPy on every mesh of the game (DECISIONS.md, 2026-12-14).
// ROLE: Rules
// TALKS TO: launcher/Core/Rules/UnityFieldReader.cs, launcher/Core/Shapes/MeshObject.cs, launcher/Core/Shapes/SubmeshEntry.cs, launcher/Core/Shapes/VertexChannel.cs, launcher/Core/Shapes/VertexStream.cs, launcher/Core/Shapes/PackedVector.cs
// EDIT HERE: the field order is Read and its helpers; the byte sizes of the walked-over items are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class MeshObjectRules
{
    public const int ClassId = 43;
    private const int SubmeshBytes = 44;             // first byte, index count, topology, first vertex, vertex count, local bounds
    private const int SubmeshTailBytes = 8 + 24;
    private const int BlendVertexBytes = 40;         // vertex, normal, tangent, index
    private const int BlendShapeBytes = 12;          // first vertex, vertex count, has normals and tangents
    private const int BlendChannelTailBytes = 12;    // name hash, frame index, frame count
    private const int MatrixBytes = 64;
    private const int SkinBytes = 32;                // four weights, four bone indices
    private const int StreamBytes = 12;
    private const int CompressionFlagBytes = 4;      // stream compression, readable, keep vertices, keep indices
    private const int BoundsBytes = 24;
    private const int FloatPackedVectors = 5;
    private const int PackedVectors = 11;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // One Mesh's bytes -> its fields; throws FormatException when the bytes do not hold them.
    public static MeshObject Read(byte[] body)
    {
        var reader = new UnityFieldReader(body);
        string name = reader.String();
        IReadOnlyList<SubmeshEntry> submeshes = Submeshes(reader);
        SkipBlendShapes(reader);
        reader.Skip((long)reader.Count(MatrixBytes) * MatrixBytes);
        reader.Skip((long)reader.Count(4) * 4);
        reader.UInt();
        reader.Byte();
        reader.Skip(CompressionFlagBytes);
        reader.Align();
        byte[] indexBuffer = reader.Bytes();
        reader.Align();
        reader.Skip((long)reader.Count(SkinBytes) * SkinBytes);
        (int vertexCount, var channels, var streams, byte[] vertexData) = VertexData(reader);
        var compressed = Enumerable.Range(0, PackedVectors).Select(index => Packed(reader, index < FloatPackedVectors)).ToList();
        reader.Skip(BoundsBytes);
        reader.Int();
        return new MeshObject(name, submeshes, indexBuffer, vertexCount, channels, streams, vertexData, compressed);
    }

    private static List<SubmeshEntry> Submeshes(UnityFieldReader reader)
    {
        int count = reader.Count(SubmeshBytes);
        var submeshes = new List<SubmeshEntry>(count);
        for (int index = 0; index < count; index++)
        {
            long firstByte = reader.UInt();
            long indexCount = reader.UInt();
            int topology = reader.Int();
            reader.Skip(SubmeshTailBytes);
            submeshes.Add(new SubmeshEntry(firstByte, indexCount, topology));
        }
        return submeshes;
    }

    // Vertices, shapes, channels (a name and three numbers each) and full weights: walked over, never used.
    private static void SkipBlendShapes(UnityFieldReader reader)
    {
        reader.Skip((long)reader.Count(BlendVertexBytes) * BlendVertexBytes);
        reader.Skip((long)reader.Count(BlendShapeBytes) * BlendShapeBytes);
        int channels = reader.Count(4 + BlendChannelTailBytes);
        for (int channel = 0; channel < channels; channel++)
        {
            reader.String();
            reader.Skip(BlendChannelTailBytes);
        }
        reader.Skip((long)reader.Count(4) * 4);
    }

    private static (int VertexCount, List<VertexChannel> Channels, List<VertexStream> Streams, byte[] Data) VertexData(UnityFieldReader reader)
    {
        reader.UInt();
        int vertexCount = (int)Math.Min(reader.UInt(), int.MaxValue);
        int channelCount = reader.Count(4);
        var channels = new List<VertexChannel>(channelCount);
        for (int index = 0; index < channelCount; index++)
        {
            channels.Add(new VertexChannel(reader.Byte(), reader.Byte(), reader.Byte(), reader.Byte()));
        }
        int streamCount = reader.Count(StreamBytes);
        var streams = new List<VertexStream>(streamCount);
        for (int index = 0; index < streamCount; index++)
        {
            uint mask = reader.UInt();
            long offset = reader.UInt();
            int stride = reader.Byte();
            reader.Byte();
            reader.UShort();
            streams.Add(new VertexStream(mask, offset, stride));
        }
        byte[] data = reader.Bytes();
        reader.Align();
        return (vertexCount, channels, streams, data);
    }

    // Item count, then range and start for a float vector, the bytes (aligned) and the bit size (aligned).
    private static PackedVector Packed(UnityFieldReader reader, bool floats)
    {
        long itemCount = reader.UInt();
        float range = floats ? reader.Float() : 0;
        float start = floats ? reader.Float() : 0;
        byte[] data = reader.Bytes();
        reader.Align();
        int bitSize = reader.Byte();
        reader.Align();
        return new PackedVector(itemCount, range, start, data, bitSize);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/AssetExtractActions.cs)
}
