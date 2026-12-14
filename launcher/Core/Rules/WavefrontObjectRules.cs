// FILE: launcher/Core/Rules/WavefrontObjectRules.cs
// WHAT: Writes a decoded mesh as Wavefront OBJ text in UnityPy 1.25.4's own layout (MeshExporter.export_mesh_obj), so the two can be compared text for text: "g <name>", "v -x y z", "vt u v", "vn -x y z", then per sub-mesh "g <name>_<i>" and faces "f c/c/c b/b/b a/a/a" (1-based, winding reversed). Numbers are Python's "{:.9G}" of the double: .NET's "G9" in the invariant culture, with NaN as NAN and infinities as INF. No materials are written.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/MeshGeometry.cs
// EDIT HERE: the line layout is Text; MaximumCharacters is the limit of one OBJ file.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using System.Text;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class WavefrontObjectRules
{
    public const long MaximumCharacters = 512L * 1024 * 1024;
    public const string Extension = ".obj";
    private const string TooLong = "would be an OBJ file of more than {0} MiB.";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The OBJ text of one mesh named name, or the sentence when it would be too long.
    public static (string? Text, string? Problem) Text(string name, MeshGeometry geometry)
    {
        var text = new StringBuilder();
        text.Append("g ").Append(name).Append('\n');
        AppendVectors(text, "v", geometry.Positions, 3, negateFirst: true);
        AppendVectors(text, "vt", geometry.FirstUvs, 2, negateFirst: false);
        AppendVectors(text, "vn", geometry.Normals, 3, negateFirst: true);
        for (int submesh = 0; submesh < geometry.Triangles.Count; submesh++)
        {
            text.Append("g ").Append(name).Append('_').Append(submesh).Append('\n');
            AppendFaces(text, geometry.Triangles[submesh]);
            if (text.Length > MaximumCharacters)
            {
                return (null, string.Format(TooLong, MaximumCharacters / 1024 / 1024));
            }
        }
        return text.Length > MaximumCharacters ? (null, string.Format(TooLong, MaximumCharacters / 1024 / 1024)) : (text.ToString(), null);
    }

    // One line per vector; the first value negated for positions and normals (Unity is left-handed, OBJ right-handed).
    private static void AppendVectors(StringBuilder text, string tag, double[]? values, int size, bool negateFirst)
    {
        if (values is null)
        {
            return;
        }
        for (int start = 0; start + size <= values.Length; start += size)
        {
            text.Append(tag);
            for (int component = 0; component < size; component++)
            {
                double value = values[start + component];
                text.Append(' ').Append(Number(negateFirst && component == 0 ? -value : value));
            }
            text.Append('\n');
        }
    }

    // Each triangle (a, b, c) as "f c/c/c b/b/b a/a/a", 1-based.
    private static void AppendFaces(StringBuilder text, int[] triangles)
    {
        for (int start = 0; start + 3 <= triangles.Length; start += 3)
        {
            text.Append("f ");
            AppendCorner(text, triangles[start + 2] + 1).Append(' ');
            AppendCorner(text, triangles[start + 1] + 1).Append(' ');
            AppendCorner(text, triangles[start] + 1).Append('\n');
        }
    }

    private static StringBuilder AppendCorner(StringBuilder text, int index) => text.Append(index).Append('/').Append(index).Append('/').Append(index);

    // Python's format(value, ".9G"): nine significant digits, trailing zeros dropped, E notation below 1e-4 and from 1e9, "-0" kept.
    public static string Number(double value)
    {
        if (double.IsNaN(value))
        {
            return "NAN";
        }
        if (double.IsInfinity(value))
        {
            return value > 0 ? "INF" : "-INF";
        }
        return value.ToString("G9", CultureInfo.InvariantCulture);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/AssetExtractActions.cs)
}
