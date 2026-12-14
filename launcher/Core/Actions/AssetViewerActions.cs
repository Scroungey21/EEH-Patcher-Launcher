// FILE: launcher/Core/Actions/AssetViewerActions.cs
// WHAT: Lists manifest textures, reads bounded PNG files and opens their folder in Explorer.
// ROLE: Actions
// TALKS TO: launcher/Core/Connections/ExplorerConnection.cs, launcher/Core/Connections/ExtractOutputConnection.cs, launcher/Core/Rules/ExtractPlanRules.cs, launcher/Core/Shapes/AssetKind.cs, launcher/Core/Shapes/ExtractManifest.cs, launcher/Core/Shapes/ExtractedItem.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

public static class AssetViewerActions
{
    private const int MaximumImageBytes = 256 * 1024 * 1024;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static IReadOnlyList<ExtractedItem> ReadExtractedList(string? folder)
    {
        string? full = ExtractOutputConnection.FullFolder(folder ?? "");
        ExtractManifest? manifest = full is null ? null : ExtractOutputConnection.ReadManifest(full, ExtractPlanRules.ManifestFileName);
        return manifest?.Items.Where(item => item.Kind == AssetKind.Textures && IsTexturePath(item.RelativePath))
            .OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ThenBy(item => item.RelativePath, StringComparer.OrdinalIgnoreCase)
            .ToArray() ?? [];
    }

    public static byte[]? ReadExtractedImage(string folder, string relative)
    {
        string? path = TexturePath(folder, relative);
        return path is null ? null : ExtractOutputConnection.ReadBounded(path, MaximumImageBytes);
    }

    public static bool ShowExtracted(string folder, string? relative = null)
    {
        string? path = relative is null ? ExtractOutputConnection.FullFolder(folder) : TexturePath(folder, relative);
        return path is not null && ExplorerConnection.ShowInFolder(path);
    }

    private static string? TexturePath(string folder, string relative)
    {
        string? full = ExtractOutputConnection.FullFolder(folder);
        return full is null || !IsTexturePath(relative) ? null : ExtractOutputConnection.SafeTarget(full, relative);
    }

    private static bool IsTexturePath(string relative) =>
        relative.StartsWith("textures/", StringComparison.OrdinalIgnoreCase) && relative.EndsWith(".png", StringComparison.OrdinalIgnoreCase);

    // ===== 3. RUN: what executes when this file is used =====
    // Called by the Tools texture viewer.
}
