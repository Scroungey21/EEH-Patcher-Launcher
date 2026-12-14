// FILE: launcher/Core/Rules/CompressedMeshRules.cs
// WHAT: The compressed half of a Unity 4 Mesh decode, as UnityPy 1.25.4's decompress_compressed_mesh does it: the vertex count is the packed vertices' items / 3; packed vertices, first UVs (vertex count * 2 items), normals (x and y packed, z = sqrt(1 - x² - y²) with its sign from the sign vector, normalised when that is negative) and the triangle index list replace what the vertex data gave, each only when its packed vector holds items.
// ROLE: Rules
// TALKS TO: launcher/Core/Rules/PackedVectorRules.cs, launcher/Core/Shapes/MeshObject.cs, launcher/Core/Shapes/PackedVector.cs
// EDIT HERE: the packed-vector positions are the constants in SETUP (the order of Unity 4's CompressedMesh).

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class CompressedMeshRules
{
    private const int PackedVertices = 0;
    private const int PackedUvs = 1;
    private const int PackedNormals = 3;
    private const int PackedNormalSigns = 6;
    private const int PackedTriangles = 9;
    private const double NormaliseThreshold = 0.00001;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The arrays the vertex data gave, with the compressed ones in their place where the mesh has them, and the unpacked triangle index list
    // (null when the mesh keeps its indices in the index buffer). Throws FormatException on broken packed data.
    public static (double[]? Positions, double[]? Normals, double[]? Uvs, long[]? Indices) Apply(MeshObject mesh, double[]? positions, double[]? normals, double[]? uvs)
    {
        PackedVector vertices = mesh.Compressed[PackedVertices];
        long vertexCount = vertices.ItemCount / 3;
        if (vertices.ItemCount > 0)
        {
            if (vertices.ItemCount % 3 != 0)
            {
                throw new FormatException("the packed vertices are not whole triples");
            }
            positions = PackedVectorRules.Floats(vertices);
        }
        if (mesh.Compressed[PackedUvs].ItemCount > 0)
        {
            uvs = PackedVectorRules.Floats(mesh.Compressed[PackedUvs], 0, vertexCount * 2);
        }
        if (mesh.Compressed[PackedNormals].ItemCount > 0)
        {
            normals = Normals(mesh.Compressed[PackedNormals], mesh.Compressed[PackedNormalSigns], vertexCount);
        }
        long[]? indices = mesh.Compressed[PackedTriangles].ItemCount > 0 ? PackedVectorRules.Integers(mesh.Compressed[PackedTriangles]) : null;
        return (positions, normals, uvs, indices);
    }

    // vertexCount normals; those past the packed pairs or the signs stay 0, as UnityPy's zip leaves them.
    private static double[] Normals(PackedVector packed, PackedVector signVector, long vertexCount)
    {
        if (packed.ItemCount % 2 != 0)
        {
            throw new FormatException("the packed normals are not whole pairs");
        }
        double[] pairs = PackedVectorRules.Floats(packed);
        long[] signs = PackedVectorRules.Integers(signVector);
        var normals = new double[vertexCount * 3];
        long filled = Math.Min(vertexCount, Math.Min(pairs.Length / 2, signs.Length));
        for (long vertex = 0; vertex < filled; vertex++)
        {
            (double x, double y, double z) = Rebuild(pairs[vertex * 2], pairs[(vertex * 2) + 1]);
            normals[vertex * 3] = x;
            normals[(vertex * 3) + 1] = y;
            normals[(vertex * 3) + 2] = signs[vertex] == 0 ? -z : z;
        }
        return normals;
    }

    // z from x and y on the unit sphere; when x² + y² is over 1, (x, y, 0) normalised instead.
    private static (double X, double Y, double Z) Rebuild(double x, double y)
    {
        double zSquared = 1 - (x * x) - (y * y);
        if (zSquared >= 0)
        {
            return (x, y, Math.Sqrt(zSquared));
        }
        double length = Math.Sqrt((x * x) + (y * y));
        if (length <= NormaliseThreshold)
        {
            return (0, 0, 0);
        }
        double inverse = 1.0 / length;
        return (x * inverse, y * inverse, 0 * inverse);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Rules/MeshGeometryRules.cs)
}
