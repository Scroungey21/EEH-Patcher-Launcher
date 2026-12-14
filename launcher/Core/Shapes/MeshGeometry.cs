// FILE: launcher/Core/Shapes/MeshGeometry.cs
// WHAT: A decoded mesh ready for the OBJ text: positions (3 per vertex), normals (3 per vertex) and first UVs (2 per vertex), each null when absent, and the triangles of each sub-mesh (3 vertex indices each). Numbers are doubles, as UnityPy computes them.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
namespace EEH.Core.Shapes;

public sealed record MeshGeometry(double[] Positions, double[]? Normals, double[]? FirstUvs, IReadOnlyList<int[]> Triangles)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
