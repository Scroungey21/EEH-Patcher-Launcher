// FILE: launcher/Core/Actions/AndroidTexturePackageActions.cs
// WHAT: Turn edited local Android workspace PNGs into a validated installable texture mod ZIP with a reduced asset index.
// ROLE: Actions
// TALKS TO: launcher/Core/Actions/WorkspaceTextureActions.cs, launcher/Core/Actions/AssetExtractActions.cs, launcher/Core/Actions/InstallActions.cs, launcher/Core/Connections/ExtractOutputConnection.cs, launcher/Core/Connections/UnityWorkspaceConnection.cs, launcher/Core/Connections/ZipArchiveConnection.cs, launcher/Core/Connections/ZipPackageConnection.cs, launcher/Core/Rules/AndroidModRules.cs, launcher/Core/Rules/ModArchiveRules.cs, launcher/Core/Rules/ModManifestRules.cs, launcher/Core/Rules/ModRules.cs, launcher/Core/Rules/SemanticVersionRules.cs, launcher/Core/Rules/UnityWorkspaceAuditRules.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/AndroidTexturePackageArguments.cs, launcher/Core/Shapes/AndroidTexturePackage.cs, launcher/Core/Shapes/ArchiveEntry.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/ExtractManifest.cs, launcher/Core/Shapes/Install.cs, launcher/Core/Shapes/ModClass.cs, launcher/Core/Shapes/ModFile.cs, launcher/Core/Shapes/ModFileOperation.cs, launcher/Core/Shapes/ModKind.cs, launcher/Core/Shapes/ModManifest.cs, launcher/Core/Shapes/ModPlatform.cs, launcher/Core/Shapes/ModValidation.cs, launcher/Core/Shapes/ProgressLine.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json;
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

public static class AndroidTexturePackageActions
{
    public const string PackageKey = "package";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static ActionResult Create(AndroidTexturePackageArguments arguments, IProgress<ProgressLine>? progress,
        CancellationToken cancellation)
    {
        if (cancellation.IsCancellationRequested) return Cancelled();
        string? workspace = ExtractOutputConnection.FullFolder(arguments.Workspace ?? "");
        string? output = ExtractOutputConnection.FullFolder(arguments.Output ?? "");
        if (workspace is null || output is null || !output.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            return Invalid("Choose an exported Android workspace and an absolute new .zip output path.");
        workspace = ExtractOutputConnection.FinalPath(workspace);
        string destination = ExtractOutputConnection.FinalPath(output);
        if (DestinationProblem(workspace, output, destination) is string destinationProblem) return Invalid(destinationProblem);
        if (MetadataProblem(arguments) is string metadataProblem)
            return ActionResult.Failure(ErrorCode.ModInvalid, metadataProblem);
        try
        {
            return CreatePackage(arguments, workspace, destination, progress, cancellation);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { return Cancelled(); }
        catch (FormatException problem) { return ActionResult.Failure(ErrorCode.ModInvalid, problem.Message); }
    }

    private static string? MetadataProblem(AndroidTexturePackageArguments arguments) =>
        ModManifestRules.IdProblem(arguments.Id?.Trim() ?? "") ?? ModManifestRules.NameProblem(arguments.Name?.Trim() ?? "") ??
        SemanticVersionRules.Parse(arguments.Version?.Trim() ?? "").Problem;

    private static string? DestinationProblem(string workspace, string output, string destination)
    {
        if (UnityWorkspaceConnection.Exists(output) || UnityWorkspaceConnection.Exists(destination))
            return "The ZIP already exists. Choose a new file name.";
        string? problem = AssetExtractActions.FolderProblem(output, destination, workspace);
        if (problem is not null) return problem;
        ActionResult detected = InstallActions.Detect(null);
        return detected.Ok && detected.Data?[InstallActions.InstallKey] is Install install
            ? AssetExtractActions.FolderProblem(output, destination, install.Folder) : null;
    }

    private static ActionResult CreatePackage(AndroidTexturePackageArguments arguments, string workspace, string output,
        IProgress<ProgressLine>? progress, CancellationToken cancellation)
    {
        ExtractManifest? index = UnityWorkspaceConnection.ReadIndex(workspace, requireAllItems: true);
        if (index is not { Platform: "android" }) return Invalid("Choose an exported Android Unity workspace with its original asset index.");
        if (UnityWorkspaceAuditRules.IndexProblem(index) is string problem) return Invalid(problem);
        IReadOnlyList<WorkspaceTextureActions.Edit> edits =
            WorkspaceTextureActions.ReadIndexedEdits(workspace, index, "android", null, progress, cancellation);
        byte[] indexBytes = JsonSerializer.SerializeToUtf8Bytes(index with { GameFolder = "", Items = edits.Select(edit => edit.Asset).ToArray() });
        ModManifest manifest = MakeManifest(arguments, indexBytes, edits);
        byte[] manifestBytes = JsonSerializer.SerializeToUtf8Bytes(manifest);
        ModValidation validation = ModManifestRules.Check(manifestBytes);
        if (validation.Manifest is null)
            return ActionResult.Failure(ErrorCode.ModInvalid, validation.Problems.First().Message);
        (long size, string? hash, string? writeProblem) = ZipPackageConnection.Publish(output, Entries(manifestBytes, indexBytes, edits, progress),
            path => VerifyPackage(path, validation.Manifest), cancellation);
        if (hash is null) return ActionResult.Failure(ErrorCode.ExtractWriteFailed, $"The texture mod ZIP could not be written. {writeProblem}");
        var report = new AndroidTexturePackage(output, manifest.Id, manifest.Name, manifest.Version, edits.Count, size, hash);
        return ActionResult.Success(new Dictionary<string, object?> { [PackageKey] = report });
    }

    private static ModManifest MakeManifest(AndroidTexturePackageArguments arguments, byte[] index,
        IReadOnlyList<WorkspaceTextureActions.Edit> edits)
    {
        var files = new List<ModFile> { new(AndroidModRules.IndexPath, ModFileOperation.Replace, ExtractOutputConnection.Hash(index)) };
        files.AddRange(edits.Select(edit => new ModFile(AndroidModRules.PayloadPrefix + edit.Asset.RelativePath,
            ModFileOperation.Replace, edit.EditedHash)));
        return new ModManifest(arguments.Id?.Trim() ?? "", arguments.Name?.Trim() ?? "", arguments.Version?.Trim() ?? "",
            ModRules.RestorationBuild, [ModPlatform.Android], ModKind.Textures, ModClass.OptionalEnhancement, files,
            new Dictionary<string, string>(), []);
    }

    private static IEnumerable<(string Name, Func<byte[]> Read)> Entries(byte[] manifest, byte[] index,
        IReadOnlyList<WorkspaceTextureActions.Edit> edits, IProgress<ProgressLine>? progress)
    {
        yield return (ModRules.ManifestName, () => manifest);
        yield return (AndroidModRules.IndexPath, () => index);
        progress?.Report(new ProgressLine("packing edited textures", 0, edits.Count));
        for (int position = 0; position < edits.Count; position++)
        {
            WorkspaceTextureActions.Edit edit = edits[position];
            yield return (AndroidModRules.PayloadPrefix + edit.Asset.RelativePath, () => WorkspaceTextureActions.ReadPackagePng(edit));
            progress?.Report(new ProgressLine("packing edited textures", position + 1, edits.Count));
        }
    }

    private static string? VerifyPackage(string path, ModManifest manifest)
    {
        (IReadOnlyList<ArchiveEntry>? entries, string? problem) = ZipArchiveConnection.ListEntries(path);
        return entries is null ? problem ?? "The new texture mod ZIP could not be read."
            : ModArchiveRules.EntriesProblem("Texture mod ZIP", entries) ?? ModArchiveRules.LayoutProblem("Texture mod ZIP", entries, manifest);
    }

    private static ActionResult Invalid(string message) => ActionResult.Failure(ErrorCode.InvalidArgument, message);

    private static ActionResult Cancelled() => ActionResult.Failure(ErrorCode.Cancelled, "Texture packaging was stopped.");

    // ===== 3. RUN: what executes when this file is used =====
    // The Tools screen and eeh-core unity-texture-package call Create.
}
