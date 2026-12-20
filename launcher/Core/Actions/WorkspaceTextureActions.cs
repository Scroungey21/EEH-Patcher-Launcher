// FILE: launcher/Core/Actions/WorkspaceTextureActions.cs
// WHAT: Verifies indexed workspace texture edits and encodes them into checked private Unity asset containers.
// ROLE: Actions
// TALKS TO: launcher/Core/Actions/AssetReadActions.cs, launcher/Core/Connections/ExtractOutputConnection.cs, launcher/Core/Connections/ImageConnection.cs, launcher/Core/Rules/AndroidModRules.cs, launcher/Core/Rules/HashRules.cs, launcher/Core/Rules/TextureDecodeRules.cs, launcher/Core/Rules/TextureObjectRules.cs, launcher/Core/Rules/TextureWriteRules.cs, launcher/Core/Shapes/AssetFileIndex.cs, launcher/Core/Shapes/AssetKind.cs, launcher/Core/Shapes/ExtractManifest.cs, launcher/Core/Shapes/ExtractedItem.cs, launcher/Core/Shapes/RgbaImage.cs, launcher/Core/Shapes/TextureObject.cs, launcher/Core/Shapes/UnityObjectEntry.cs, launcher/Core/Shapes/ProgressLine.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

internal static class WorkspaceTextureActions
{
    private const int AndroidBuildTarget = 13;
    private const int WindowsBuildTarget = 5;
    private const int Windows64BuildTarget = 19;
    private const int MaximumPngBytes = (int)TextureDecodeRules.MaximumRgbaBytes + 4 * 1024 * 1024;
    internal sealed record Edit(ExtractedItem Asset, string EditedHash, string Workspace);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // WHY LONG: one pass keeps identity, hash checks, cancellation and progress synchronized.
    public static IReadOnlyList<Edit> ReadIndexedEdits(string workspace, ExtractManifest? index, string platform,
        IReadOnlyDictionary<string, string>? expectedPngs, IProgress<ProgressLine>? progress, CancellationToken cancellation)
    {
        if (index is null || (index.Platform ?? "windows") != platform)
        {
            throw new FormatException($"Choose a Unity workspace exported from {DisplayPlatform(platform)} with its original asset index.");
        }
        var edits = new List<Edit>();
        var identities = new HashSet<(string, long)>();
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        ExtractedItem[] textures = index.Items.Where(item => item.Kind == AssetKind.Textures).ToArray();
        progress?.Report(new ProgressLine("checking indexed textures", 0, textures.Length));
        for (int position = 0; position < textures.Length; position++)
        {
            cancellation.ThrowIfCancellationRequested();
            ExtractedItem item = textures[position];
            if (string.IsNullOrWhiteSpace(item.Source) || !AndroidModRules.IsWorkspaceTexture(item.RelativePath) || !IsSha256(item.Sha256) ||
                !paths.Add(item.RelativePath) || !identities.Add((item.Source, item.PathId)))
            {
                throw Invalid(item, "has invalid or duplicate texture metadata in the workspace index.");
            }
            string? hash = ExtractOutputConnection.ExistingSha256(workspace, item.RelativePath);
            if (!IsSha256(hash)) throw Invalid(item, "is missing, unreadable, or outside the workspace.");
            CheckStoredHash(item, hash!, expectedPngs);
            if (!string.Equals(hash, item.Sha256, StringComparison.OrdinalIgnoreCase)) edits.Add(new Edit(item, hash!, workspace));
            progress?.Report(new ProgressLine("checking indexed textures", position + 1, textures.Length));
        }
        if (expectedPngs is not null && (paths.Count != index.Items.Count || edits.Count != expectedPngs.Count))
            throw new FormatException($"The {DisplayPlatform(platform)} mod index must match exactly the edited texture PNGs in the package.");
        if (edits.Count == 0) throw new FormatException("The Unity workspace contains no edited texture PNGs.");
        return edits;
    }

    public static byte[] ReadPackagePng(Edit edit)
    {
        ExtractedItem item = edit.Asset;
        if (item.Width is not int width || item.Height is not int height || width <= 0 || height <= 0 ||
            width > TextureDecodeRules.MaximumSide || height > TextureDecodeRules.MaximumSide ||
            (long)width * height * 4 > TextureDecodeRules.MaximumRgbaBytes)
            throw Invalid(item, "has invalid or unsupported indexed dimensions.");
        return ReadPngData(edit.Workspace, item, edit.EditedHash, width, height).Bytes;
    }

    private static void CheckStoredHash(ExtractedItem item, string hash, IReadOnlyDictionary<string, string>? expectedPngs)
    {
        if (expectedPngs is not null && (!expectedPngs.TryGetValue(item.RelativePath, out string? stored) || !HashRules.Same(hash, stored)))
            throw Invalid(item, "is unlisted or has changed since mod installation.");
    }

    public static IReadOnlyList<(long Offset, int Length)> ApplyContainer(string folder, string source, Edit[] edits,
        string platform, Action<long, byte[]> write, CancellationToken cancellation)
    {
        (AssetFileIndex? index, string? problem) = AssetReadActions.Index(folder, source);
        if (index is null || !MatchesPlatform(index.Platform, platform))
        {
            throw new FormatException($"Cannot read {source} as {(platform == "android" ? "an" : "a")} {DisplayPlatform(platform)} Unity asset container. {problem}");
        }
        var entries = index.Objects.GroupBy(entry => entry.PathId).ToDictionary(group => group.Key, group => group.ToArray());
        var ranges = new List<(long, int)>();
        foreach (var edit in edits)
        {
            cancellation.ThrowIfCancellationRequested();
            if (!entries.TryGetValue(edit.Asset.PathId, out var matches) || matches is not [{ ClassId: TextureObjectRules.ClassId }])
            {
                throw Invalid(edit.Asset, $"does not identify a unique Texture2D in the matching {DisplayPlatform(platform)} build.");
            }
            UnityObjectEntry entry = matches[0];
            if (index.Objects.Any(other => !ReferenceEquals(entry, other) &&
                other.Start < entry.Start + entry.Size && other.Start + other.Size > entry.Start))
            {
                throw Invalid(edit.Asset, "overlaps another Unity object.");
            }
            if (ApplyTexture(edit, folder, entry, platform, write) is { } changed)
            {
                ranges.Add(changed);
            }
        }
        return ranges;
    }

    private static bool MatchesPlatform(int target, string platform) => platform == "android" ? target == AndroidBuildTarget
        : platform == "windows" && (target is WindowsBuildTarget or Windows64BuildTarget);

    private static string DisplayPlatform(string platform) => platform == "android" ? "Android" : "Windows";

    private static (long Offset, int Length)? ApplyTexture(Edit edit, string folder, UnityObjectEntry entry, string platform,
        Action<long, byte[]> write)
    {
        ExtractedItem item = edit.Asset;
        (byte[]? body, string? problem) = AssetReadActions.ReadBody(folder, item.Source, entry);
        if (body is null) throw Invalid(item, problem!);
        TextureObject texture = TextureObjectRules.Read(body, out int start);
        if (texture.Name != item.Name || texture.Width != item.Width || texture.Height != item.Height ||
            TextureDecodeRules.FormatName(texture.Format) != item.Format)
        {
            throw Invalid(item, $"does not match the {DisplayPlatform(platform)} texture.");
        }
        if (TextureWriteRules.LayoutProblem(texture) is string layoutProblem) throw Invalid(item, layoutProblem);
        RgbaImage original = TextureDecodeRules.Decode(texture);
        byte[]? baseline = ImageConnection.EncodePng(original);
        if (baseline is null || !string.Equals(ExtractOutputConnection.Hash(baseline), item.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            throw Invalid(item, $"has a different original image. Export a workspace from the matching {DisplayPlatform(platform)} build.");
        }
        RgbaImage replacement = ReadPng(edit.Workspace, item, edit.EditedHash, texture.Width, texture.Height);
        if (original.Pixels.AsSpan().SequenceEqual(replacement.Pixels)) return null;
        byte[] pixels = TextureWriteRules.Encode(texture, replacement, original);
        if (texture.ImageData.AsSpan().SequenceEqual(pixels)) return null;
        long offset = entry.Start + start;
        write(offset, pixels);
        return (offset, pixels.Length);
    }

    private static RgbaImage ReadPng(string workspace, ExtractedItem item, string editedHash, int width, int height)
        => ReadPngData(workspace, item, editedHash, width, height).Image;

    private static (byte[] Bytes, RgbaImage Image) ReadPngData(string workspace, ExtractedItem item, string editedHash, int width, int height)
    {
        string? path = ExtractOutputConnection.SafeTarget(workspace, item.RelativePath);
        byte[]? png = path is null ? null : ExtractOutputConnection.ReadBounded(path, MaximumPngBytes);
        if (png is null || !string.Equals(editedHash, ExtractOutputConnection.Hash(png), StringComparison.OrdinalIgnoreCase))
        {
            throw Invalid(item, "changed during export or exceeds the PNG size limit.");
        }
        RgbaImage? image = ImageConnection.DecodeCompletePng(png, (long)width * height);
        return image is not null && image.Width == width && image.Height == height
            ? (png, image)
            : throw Invalid(item, $"must be a valid {width} × {height} PNG.");
    }

    private static FormatException Invalid(ExtractedItem item, string reason) => new($"{item.RelativePath} {reason}");

    private static bool IsSha256(string? hash) => hash is { Length: 64 } && hash.All(char.IsAsciiHexDigit);

    // ===== 3. RUN: what executes when this file is used =====
    // Android export and Windows local mod preparation supply their own private container writers.
}
