// FILE: launcher/Core/Actions/WindowsTextureModActions.cs
// WHAT: Build and install a local Windows texture mod from changed indexed workspace PNGs and verified matching local containers.
// ROLE: Actions
// TALKS TO: launcher/Core/Actions/WorkspaceTextureActions.cs, launcher/Core/Actions/InstallActions.cs, launcher/Core/Actions/ModPlanActions.cs, launcher/Core/Actions/ModsActions.cs, launcher/Core/Actions/ModStoreActions.cs, launcher/Core/Connections/ExtractOutputConnection.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/ModBackupConnection.cs, launcher/Core/Connections/ModGameFileConnection.cs, launcher/Core/Connections/ModRecordConnection.cs, launcher/Core/Connections/PatchFolderConnection.cs, launcher/Core/Connections/UnityWorkspaceConnection.cs, launcher/Core/Connections/WindowsTextureStageConnection.cs, launcher/Core/Rules/HashRules.cs, launcher/Core/Rules/ModManifestRules.cs, launcher/Core/Rules/ModPathRules.cs, launcher/Core/Rules/ModRules.cs, launcher/Core/Rules/SemanticVersionRules.cs, launcher/Core/Rules/UnityWorkspaceAuditRules.cs, launcher/Core/Rules/ZipArchiveRules.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/WindowsTextureModArguments.cs, launcher/Core/Shapes/WindowsTextureModInstall.cs, launcher/Core/Shapes/DeployedFile.cs, launcher/Core/Shapes/DeployedOriginal.cs, launcher/Core/Shapes/DeployedState.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/ExtractManifest.cs, launcher/Core/Shapes/Install.cs, launcher/Core/Shapes/ModClass.cs, launcher/Core/Shapes/ModFile.cs, launcher/Core/Shapes/ModFileOperation.cs, launcher/Core/Shapes/ModKind.cs, launcher/Core/Shapes/ModManifest.cs, launcher/Core/Shapes/ModPlatform.cs, launcher/Core/Shapes/ModValidation.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Shapes/ModInstallArguments.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json;
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

public static class WindowsTextureModActions
{
    public const string InstallKey = "workspaceTextureMod";
    private const string DataPrefix = "epic_Data/";
    private sealed record Container(string Source, string GamePath, string Hash, long Size, int Textures);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static ActionResult Install(WindowsTextureModArguments arguments, IProgress<ProgressLine>? progress, CancellationToken cancellation)
    {
        if (cancellation.IsCancellationRequested) return Cancelled();
        string? workspace = ExtractOutputConnection.FullFolder(arguments.Workspace ?? "");
        if (workspace is null) return Invalid("Choose an exported Windows Unity workspace.");
        workspace = ExtractOutputConnection.FinalPath(workspace);
        string id = arguments.Id?.Trim() ?? "", name = arguments.Name?.Trim() ?? "", version = arguments.Version?.Trim() ?? "";
        string? metadata = ModManifestRules.IdProblem(id) ?? ModManifestRules.NameProblem(name) ?? SemanticVersionRules.Parse(version).Problem;
        if (metadata is not null) return ActionResult.Failure(ErrorCode.ModInvalid, metadata);
        ActionResult detected = InstallActions.Detect(arguments.Path);
        if (!detected.Ok) return detected;
        var install = (Install)detected.Data![InstallActions.InstallKey]!;
        ExtractManifest? index = UnityWorkspaceConnection.ReadIndex(workspace, requireAllItems: true);
        if (index is null || (index.Platform ?? "windows") != "windows") return Invalid("Choose an exported Windows Unity workspace with its original asset index.");
        if (UnityWorkspaceAuditRules.IndexProblem(index) is string indexProblem) return Invalid(indexProblem);
        using WindowsTextureStageConnection? stage = WindowsTextureStageConnection.Create();
        if (stage is null) return ActionResult.Failure(ErrorCode.ExtractWriteFailed, "A private Windows texture staging folder could not be created.");
        try
        {
            var edits = WorkspaceTextureActions.ReadIndexedEdits(workspace, index, "windows", null, progress, cancellation);
            return PrepareAndInstall(arguments, id, name, version, install, edits, stage, progress, cancellation);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { return Cancelled(); }
        catch (FormatException problem) { return ActionResult.Failure(ErrorCode.ModInvalid, problem.Message); }
    }

    private static ActionResult PrepareAndInstall(WindowsTextureModArguments arguments, string id, string name, string version, Install install,
        IReadOnlyList<WorkspaceTextureActions.Edit> edits, WindowsTextureStageConnection stage, IProgress<ProgressLine>? progress, CancellationToken cancellation)
    {
        (IReadOnlyList<Container>? containers, ActionResult? refused) = Prepare(install, edits, stage, progress, cancellation);
        if (containers is null) return refused!;
        int textures = containers.Sum(container => container.Textures);
        if (textures == 0) return ActionResult.Failure(ErrorCode.ModInvalid, "The selected PNG edits do not change any stored texture pixels.");
        var manifest = new ModManifest(id, name, version, ModRules.RestorationBuild, [ModPlatform.Windows], ModKind.Textures,
            ModClass.OptionalEnhancement, containers.Select(container => new ModFile(container.GamePath, ModFileOperation.Replace, container.Hash)).ToArray(),
            new Dictionary<string, string>(), []);
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(manifest);
        ModValidation validation = ModManifestRules.Check(bytes);
        if (validation.Manifest is null) return ActionResult.Failure(ErrorCode.ModInvalid, validation.Problems.First().Message);
        if (containers.Any(container => container.Size > ZipArchiveRules.MaximumEntryBytes) ||
            containers.Sum(container => container.Size) + bytes.Length > ZipArchiveRules.MaximumTotalBytes)
            return ActionResult.Failure(ErrorCode.ModInvalid, "The touched Windows containers exceed the local mod archive size limits.");
        cancellation.ThrowIfCancellationRequested();
        progress?.Report(new ProgressLine("preparing local mod", 0, 1));
        string? problem = stage.WriteZip(ModRules.ManifestName, bytes, containers.Select(container => (container.GamePath, container.Source)), cancellation);
        if (problem is not null) return ActionResult.Failure(ErrorCode.ExtractWriteFailed, $"The local mod could not be staged. {problem}");
        cancellation.ThrowIfCancellationRequested();
        progress?.Report(new ProgressLine("preparing local mod", 1, 1));
        ActionResult stored = ModsActions.Install(new ModInstallArguments(stage.ZipPath, arguments.Replace), progress, cancellation);
        return stored.Ok ? ActionResult.Success(new Dictionary<string, object?>(stored.Data!)
        {
            [InstallKey] = new WindowsTextureModInstall(id, name, version, textures, containers.Count),
        }) : stored;
    }

    private static (IReadOnlyList<Container>? Containers, ActionResult? Refused) Prepare(Install install,
        IReadOnlyList<WorkspaceTextureActions.Edit> edits, WindowsTextureStageConnection stage, IProgress<ProgressLine>? progress, CancellationToken cancellation)
    {
        using IDisposable? installLock = PatchFolderConnection.LockInstall(FileSystemConnection.FinalPath(install.Folder));
        using IDisposable? modsLock = installLock is null ? null : ModRecordConnection.LockOperation();
        if (installLock is null || modsLock is null)
            return (null, ActionResult.Failure(ErrorCode.OperationInProgress, "Another launcher operation is using the Windows installation or mod store."));
        (ModPlanActions.ModState? state, ActionResult? failure) = ModPlanActions.StateOf(install.Folder, null);
        if (state is null) return (null, failure!);
        if (state.Mismatch is not null) return (null, ActionResult.Failure(state.Mismatch.Code, state.Mismatch.Message));
        if (state.RecordLost || ModStoreActions.ReadJournal().Journal is not null)
            return (null, ActionResult.Failure(ErrorCode.ModRecordInvalid, "Finish or repair the existing mod operation before preparing a new texture mod."));
        var groups = edits.GroupBy(edit => edit.Asset.Source, StringComparer.OrdinalIgnoreCase).ToArray();
        var containers = new List<Container>();
        for (int position = 0; position < groups.Length; position++)
        {
            cancellation.ThrowIfCancellationRequested();
            progress?.Report(new ProgressLine("preparing Windows containers", position, groups.Length));
            Container? container = PrepareContainer(state, groups[position].Key, groups[position].ToArray(), stage, cancellation);
            if (container is not null) containers.Add(container);
        }
        progress?.Report(new ProgressLine("preparing Windows containers", groups.Length, groups.Length));
        return (containers, null);
    }

    private static Container? PrepareContainer(ModPlanActions.ModState state, string source, WorkspaceTextureActions.Edit[] edits,
        WindowsTextureStageConnection stage, CancellationToken cancellation)
    {
        string gamePath = DataPrefix + source;
        if (ModPathRules.Problem(ModKind.Textures, gamePath) is string pathProblem)
            throw new FormatException($"{source} {pathProblem}.");
        (string original, string? expectedHash) = OriginalOf(state, gamePath);
        (string? copied, long size, string? copyProblem) = stage.CopyContainer(original, source);
        if (copied is null) throw new FormatException($"{source} could not be copied safely: {copyProblem}");
        if (!HashRules.Same(copied, expectedHash ?? FileSystemConnection.Sha256OfFile(original)))
            throw new FormatException($"{source} does not match its recorded original or changed during preparation.");
        int count = WorkspaceTextureActions.ApplyContainer(stage.Folder, source, edits, "windows",
            (offset, pixels) => stage.WriteImage(source, offset, pixels), cancellation).Count;
        if (count == 0) return null;
        string hash = FileSystemConnection.Sha256OfFile(stage.ContainerPath(source))
            ?? throw new FormatException($"{source} could not be hashed after editing.");
        return new Container(source, gamePath, hash, size, count);
    }

    private static (string File, string? ExpectedHash) OriginalOf(ModPlanActions.ModState state, string gamePath)
    {
        DeployedFile? deployed = state.Record?.Files.FirstOrDefault(file => ModRules.SameSlot(file.Path, gamePath));
        if (deployed is null)
        {
            (string? path, string? problem) = ModGameFileConnection.TargetOf(state.Install, gamePath);
            return path is not null ? (path, null) : throw new FormatException($"{gamePath}: {problem}");
        }
        DeployedOriginal original = deployed.Original;
        if (deployed.State != DeployedState.Deployed || !original.Present || original.Sha256 is not string hash)
            throw new FormatException($"{gamePath} has no verified kept original.");
        string blob = ModBackupConnection.BlobPath(hash);
        if (FileSystemConnection.IsLink(blob) || !ModBackupConnection.BlobExists(hash))
            throw new FormatException($"{gamePath} is missing its verified original container.");
        return (blob, hash);
    }

    private static ActionResult Invalid(string message) => ActionResult.Failure(ErrorCode.InvalidArgument, message);

    private static ActionResult Cancelled() => ActionResult.Failure(ErrorCode.Cancelled, "Windows texture mod preparation was stopped.");

    // ===== 3. RUN: what executes when this file is used =====
    // The Tools screen and eeh-core unity-install-windows-textures call Install.
}
