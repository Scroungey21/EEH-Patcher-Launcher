// FILE: launcher/Core/Rules/AndroidModRules.cs
// WHAT: Reserves Android texture payload paths and checks which platform a mod can run on.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/ModFile.cs, launcher/Core/Shapes/ModFileOperation.cs, launcher/Core/Shapes/ModKind.cs, launcher/Core/Shapes/ModManifest.cs, launcher/Core/Shapes/ModPlatform.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

internal static class AndroidModRules
{
    public const string PayloadPrefix = "android/";
    public const string IndexPath = PayloadPrefix + "eeh-asset-index.json";
    public const string WorkspaceTexturePrefix = "Assets/Extracted/Textures/";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static bool IsPayload(string path) => path.StartsWith(PayloadPrefix, StringComparison.OrdinalIgnoreCase);

    public static bool RunsOn(ModManifest manifest, ModPlatform platform) =>
        manifest.Platforms.Contains(platform) && manifest.Files.Any(file => IsPayload(file.Path) == (platform == ModPlatform.Android));

    public static bool IsWorkspaceTexture(string path) =>
        path.StartsWith(WorkspaceTexturePrefix, StringComparison.Ordinal) && path.EndsWith(".png", StringComparison.OrdinalIgnoreCase);

    public static string? PathProblem(ModKind kind, string path) =>
        kind == ModKind.Textures && (path == IndexPath || (path.StartsWith(PayloadPrefix, StringComparison.Ordinal) && IsWorkspaceTexture(path[PayloadPrefix.Length..])))
            ? null
            : "must be the Android asset index or an Android workspace texture PNG in a textures mod";

    public static string? PayloadProblem(IReadOnlyList<ModPlatform> platforms, IReadOnlyList<ModFile> files)
    {
        ModFile[] android = files.Where(file => IsPayload(file.Path)).ToArray();
        if (android.Length == 0) return null;
        if (!platforms.Contains(ModPlatform.Android) || (!platforms.Contains(ModPlatform.Windows) && android.Length != files.Count))
        {
            return "Declare the platform for each payload in platforms.";
        }
        if (android.Length < 2 || android.All(file => file.Path != IndexPath))
        {
            return "An Android textures mod needs android/eeh-asset-index.json and at least one indexed PNG.";
        }
        return android.All(file => file.Operation == ModFileOperation.Replace) ? null : "Android texture payload entries must use replace.";
    }

    // ===== 3. RUN: what executes when this file is used =====
    // Mod manifest validation and profile selection call these rules.
}
