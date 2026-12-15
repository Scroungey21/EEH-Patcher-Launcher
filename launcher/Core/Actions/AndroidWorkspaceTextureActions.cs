// FILE: launcher/Core/Actions/AndroidWorkspaceTextureActions.cs
// WHAT: Reads changed indexed PNGs from a Unity workspace and applies them to the staged Android build before signing.
// ROLE: Actions
// TALKS TO: launcher/Core/Actions/AssetReadActions.cs, launcher/Core/Connections/AndroidUnityAssetsConnection.cs, launcher/Core/Connections/ExtractOutputConnection.cs, launcher/Core/Connections/ImageConnection.cs, launcher/Core/Connections/UnityWorkspaceConnection.cs, launcher/Core/Rules/AndroidModRules.cs, launcher/Core/Rules/HashRules.cs, launcher/Core/Rules/TextureDecodeRules.cs, launcher/Core/Rules/TextureObjectRules.cs, launcher/Core/Rules/TextureWriteRules.cs, launcher/Core/Shapes/AssetFileIndex.cs, launcher/Core/Shapes/AssetKind.cs, launcher/Core/Shapes/ExtractManifest.cs, launcher/Core/Shapes/ExtractedItem.cs, launcher/Core/Shapes/RgbaImage.cs, launcher/Core/Shapes/TextureObject.cs, launcher/Core/Shapes/UnityObjectEntry.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

internal static class AndroidWorkspaceTextureActions
{
    private const int AndroidBuildTarget = 13;
    private const int MaximumPngBytes = (int)TextureDecodeRules.MaximumRgbaBytes + 4 * 1024 * 1024;
    internal sealed record Edit(ExtractedItem Asset, string EditedHash, string Workspace);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static IReadOnlyList<Edit> ReadWorkspace(string workspace)
    {
        if (ExtractOutputConnection.FullFolder(workspace) is not string full)
        {
            throw new FormatException("Choose the absolute path to an Android Unity workspace.");
        }
        return ReadEdits(ExtractOutputConnection.FinalPath(full));
    }

    public static int ApplyEdits(IEnumerable<Edit> changes, string apk, string staging)
    {
        var edits = changes.GroupBy(item => item.Asset.Source, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);
        int applied = AndroidUnityAssetsConnection.ApplyEdits(apk, AndroidUnityAssetsConnection.SourceFolder(staging), edits.Keys,
            (folder, source) => ApplyContainer(folder, source, edits[source]));
        return applied > 0 ? applied : throw new FormatException("The selected PNG edits do not change any stored texture pixels.");
    }

    public static IReadOnlyList<Edit> ReadEdits(string workspace, string? indexHash = null, IReadOnlyDictionary<string, string>? expectedPngs = null)
    {
        ExtractManifest? index = UnityWorkspaceConnection.ReadIndex(workspace, indexHash);
        if (index is not { Platform: "android" })
        {
            throw new FormatException("Choose a Unity workspace exported from Android with its original asset index.");
        }
        var edits = new List<Edit>();
        var identities = new HashSet<(string, long)>();
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (ExtractedItem item in index.Items.Where(item => item.Kind == AssetKind.Textures))
        {
            if (string.IsNullOrWhiteSpace(item.Source) || !AndroidModRules.IsWorkspaceTexture(item.RelativePath) || !IsSha256(item.Sha256) ||
                !paths.Add(item.RelativePath) || !identities.Add((item.Source, item.PathId)))
            {
                throw Invalid(item, "has invalid or duplicate texture metadata in the workspace index.");
            }
            string? hash = ExtractOutputConnection.ExistingSha256(workspace, item.RelativePath);
            if (!IsSha256(hash)) throw Invalid(item, "is missing, unreadable, or outside the workspace.");
            CheckStoredHash(item, hash!, expectedPngs);
            if (!string.Equals(hash, item.Sha256, StringComparison.OrdinalIgnoreCase)) edits.Add(new Edit(item, hash!, workspace));
        }
        if (expectedPngs is not null && (paths.Count != index.Items.Count || edits.Count != expectedPngs.Count))
            throw new FormatException("The Android mod index must match exactly the edited texture PNGs in the package.");
        if (edits.Count == 0) throw new FormatException("The Unity workspace contains no edited texture PNGs.");
        return edits;
    }

    private static void CheckStoredHash(ExtractedItem item, string hash, IReadOnlyDictionary<string, string>? expectedPngs)
    {
        if (expectedPngs is not null && (!expectedPngs.TryGetValue(item.RelativePath, out string? stored) || !HashRules.Same(hash, stored)))
            throw Invalid(item, "is unlisted or has changed since mod installation.");
    }

    private static IReadOnlyList<(long Offset, int Length)> ApplyContainer(string folder, string source, Edit[] edits)
    {
        (AssetFileIndex? index, string? problem) = AssetReadActions.Index(folder, source);
        if (index is not { Platform: AndroidBuildTarget })
        {
            throw new FormatException($"Cannot read {source} as an Android Unity asset container. {problem}");
        }
        var entries = index.Objects.GroupBy(entry => entry.PathId).ToDictionary(group => group.Key, group => group.ToArray());
        var ranges = new List<(long, int)>();
        foreach (var edit in edits)
        {
            if (!entries.TryGetValue(edit.Asset.PathId, out var matches) || matches is not [{ ClassId: TextureObjectRules.ClassId }])
            {
                throw Invalid(edit.Asset, "does not identify a unique Texture2D in the imported Android build.");
            }
            UnityObjectEntry entry = matches[0];
            if (index.Objects.Any(other => !ReferenceEquals(entry, other) &&
                other.Start < entry.Start + entry.Size && other.Start + other.Size > entry.Start))
            {
                throw Invalid(edit.Asset, "overlaps another Unity object.");
            }
            if (ApplyTexture(edit.Workspace, folder, edit.Asset, edit.EditedHash, entry) is { } changed)
            {
                ranges.Add(changed);
            }
        }
        return ranges;
    }

    private static (long Offset, int Length)? ApplyTexture(string workspace, string folder, ExtractedItem item,
        string editedHash, UnityObjectEntry entry)
    {
        (byte[]? body, string? problem) = AssetReadActions.ReadBody(folder, item.Source, entry);
        if (body is null) throw Invalid(item, problem!);
        TextureObject texture = TextureObjectRules.Read(body, out int start);
        if (texture.Name != item.Name || texture.Width != item.Width || texture.Height != item.Height ||
            TextureDecodeRules.FormatName(texture.Format) != item.Format)
        {
            throw Invalid(item, "does not match the imported Android texture.");
        }
        if (TextureWriteRules.LayoutProblem(texture) is string layoutProblem) throw Invalid(item, layoutProblem);
        RgbaImage original = TextureDecodeRules.Decode(texture);
        byte[]? baseline = ImageConnection.EncodePng(original);
        if (baseline is null || !string.Equals(ExtractOutputConnection.Hash(baseline), item.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            throw Invalid(item, "has a different original image. Export a workspace from the matching Android build.");
        }
        RgbaImage replacement = ReadPng(workspace, item, editedHash, texture.Width, texture.Height);
        if (original.Pixels.AsSpan().SequenceEqual(replacement.Pixels)) return null;
        byte[] pixels = TextureWriteRules.Encode(texture, replacement, original);
        if (texture.ImageData.AsSpan().SequenceEqual(pixels)) return null;
        long offset = entry.Start + start;
        AndroidUnityAssetsConnection.WriteImagePayload(folder, item.Source, offset, pixels);
        return (offset, pixels.Length);
    }

    private static RgbaImage ReadPng(string workspace, ExtractedItem item, string editedHash, int width, int height)
    {
        string? path = ExtractOutputConnection.SafeTarget(workspace, item.RelativePath);
        byte[]? png = path is null ? null : ExtractOutputConnection.ReadBounded(path, MaximumPngBytes);
        if (png is null || !string.Equals(editedHash, ExtractOutputConnection.Hash(png), StringComparison.OrdinalIgnoreCase))
        {
            throw Invalid(item, "changed during export or exceeds the PNG size limit.");
        }
        RgbaImage? image = ImageConnection.DecodeCompletePng(png, (long)width * height);
        return image is not null && image.Width == width && image.Height == height
            ? image
            : throw Invalid(item, $"must be a valid {width} × {height} PNG.");
    }

    private static FormatException Invalid(ExtractedItem item, string reason) => new($"{item.RelativePath} {reason}");

    private static bool IsSha256(string? hash) => hash is { Length: 64 } && hash.All(char.IsAsciiHexDigit);

    // ===== 3. RUN: what executes when this file is used =====
    // AndroidExportActions supplies the workspace edit step to the Android exporter.
}
