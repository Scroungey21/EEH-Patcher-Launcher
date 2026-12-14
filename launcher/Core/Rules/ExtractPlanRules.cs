// FILE: launcher/Core/Rules/ExtractPlanRules.cs
// WHAT: The pure decisions of extract (BUILD_PROMPT 5.6): which Unity class each kind reads, the kinds and sources a run covers, the work items of one container and kind, what to do with an existing target (skip, replace only an unchanged launcher-written file, else keep), the free-space estimate, the manifest merge and the result's problem cap.
// ROLE: Rules
// TALKS TO: launcher/Core/Rules/ExtractNameRules.cs, launcher/Core/Rules/TextureObjectRules.cs, launcher/Core/Rules/AudioObjectRules.cs, launcher/Core/Rules/MeshObjectRules.cs, launcher/Core/Rules/TextObjectRules.cs, launcher/Core/Rules/FontObjectRules.cs, launcher/Core/Shapes/AssetKind.cs, launcher/Core/Shapes/ExistingFilePolicy.cs, launcher/Core/Shapes/ExtractDecision.cs, launcher/Core/Shapes/ExtractWorkItem.cs, launcher/Core/Shapes/ExtractedItem.cs, launcher/Core/Shapes/UnityObjectEntry.cs, launcher/Core/Rules/WavefrontObjectRules.cs
// EDIT HERE: the estimate's factors and margin, MaximumProblems and ManifestFileName are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class ExtractPlanRules
{
    public const string ManifestFileName = "eeh-extract.json";
    public const int ManifestVersion = 1;
    public const int MaximumProblems = 200;
    public const long SpaceMargin = 256L * 1024 * 1024;
    public const string ChangedSinceExtracted = "The file was changed since it was extracted, or the launcher did not write it; it was left as it is.";

    // Estimated output bytes per stored byte: a PNG of a compressed texture can be several times its DXT bytes, an OBJ is text.
    private static readonly IReadOnlyDictionary<AssetKind, long> SpaceFactors = new Dictionary<AssetKind, long>
    {
        [AssetKind.Textures] = 4, [AssetKind.Audio] = 1, [AssetKind.Models] = 6, [AssetKind.Text] = 1, [AssetKind.Fonts] = 1,
    };

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static int ClassIdOf(AssetKind kind) => kind switch
    {
        AssetKind.Textures => TextureObjectRules.ClassId,
        AssetKind.Audio => AudioObjectRules.ClassId,
        AssetKind.Models => MeshObjectRules.ClassId,
        AssetKind.Text => TextObjectRules.ClassId,
        _ => FontObjectRules.ClassId,
    };

    // The extension of a kind whose files always have one (.png, .obj); null when it depends on the bytes (audio, text, fonts).
    public static string? FixedExtension(AssetKind kind) => kind switch
    {
        AssetKind.Textures => ".png",
        AssetKind.Models => WavefrontObjectRules.Extension,
        _ => null,
    };

    // The kinds a run covers, in AssetKind order without repeats: every kind when none is given.
    public static IReadOnlyList<AssetKind> Kinds(IReadOnlyList<AssetKind>? requested) =>
        Enum.GetValues<AssetKind>().Where(kind => requested is null || requested.Contains(kind)).ToList();

    // The requested source names that are not game asset files, in the order given (empty when all are, or none was requested).
    public static IReadOnlyList<string> UnknownSources(IReadOnlyList<string>? requested, IReadOnlyList<string> available) =>
        requested is null ? [] : requested.Where(name => !available.Contains(name, StringComparer.Ordinal)).ToList();

    // The work items of one container and kind, in file order, with their relative stems; or the sentence when a path would be too long.
    public static (IReadOnlyList<ExtractWorkItem>? Items, string? Problem) Items(AssetKind kind, string sourceName, IReadOnlyList<(UnityObjectEntry Entry, string Name)> objects, int folderLength)
    {
        (IReadOnlyList<string>? stems, string? problem) = ExtractNameRules.Stems(kind, sourceName, objects.Select(item => (item.Entry.PathId, item.Name)).ToList(), folderLength);
        if (stems is null)
        {
            return (null, problem);
        }
        return (objects.Select((item, position) => new ExtractWorkItem(sourceName, item.Entry, kind, item.Name, stems[position])).ToList(), null);
    }

    // existingSha256: the target's hash now (null: no file there). manifestSha256: the hash the manifest recorded for it (null: not listed).
    public static ExtractDecision Decide(ExistingFilePolicy policy, string? existingSha256, string? manifestSha256)
    {
        if (existingSha256 is null)
        {
            return ExtractDecision.Write;
        }
        if (policy == ExistingFilePolicy.Skip)
        {
            return ExtractDecision.Skip;
        }
        return manifestSha256 is not null && string.Equals(existingSha256, manifestSha256, StringComparison.OrdinalIgnoreCase) ? ExtractDecision.Replace : ExtractDecision.Keep;
    }

    // Bytes the run may write, from the stored object sizes, plus the margin.
    public static long SpaceEstimate(IEnumerable<ExtractWorkItem> items) => items.Sum(item => item.Entry.Size * SpaceFactors[item.Kind]) + SpaceMargin;

    // The earlier rows whose paths this run did not write, then this run's rows; paths compare case-insensitively, as Windows does.
    public static IReadOnlyList<ExtractedItem> Merge(IReadOnlyList<ExtractedItem> earlier, IReadOnlyList<ExtractedItem> written)
    {
        var now = written.Select(item => item.RelativePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return earlier.Where(item => !now.Contains(item.RelativePath)).Concat(written).ToList();
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/AssetExtractActions.cs)
}
