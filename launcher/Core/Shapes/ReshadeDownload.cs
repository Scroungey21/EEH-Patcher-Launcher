// FILE: launcher/Core/Shapes/ReshadeDownload.cs
// WHAT: What one ReShade install, update or adopt downloaded and unpacked into its work folder before it touches the game (2026-12-13): the two addresses with the SHA-256 the launcher computed, the files it wants in the game folder (role paths, hashes, sizes) and where each one's bytes wait.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/ReshadeFile.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
namespace EEH.Core.Shapes;

// Files holds d3d9.dll (from ReShade32.dll), ReShade.ini (the minimal one) and every reshade-shaders/Shaders and /Textures file; Sources maps each of
// those role paths to the full path of its extracted bytes in reshade\work-<stamp>\. Never serialized.
public sealed record ReshadeDownload(
    string SetupAddress,
    string SetupSha256,
    string ShadersAddress,
    string ShadersSha256,
    IReadOnlyList<ReshadeFile> Files,
    IReadOnlyDictionary<string, string> Sources)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
