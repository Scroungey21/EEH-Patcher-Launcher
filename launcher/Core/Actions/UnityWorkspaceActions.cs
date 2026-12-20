// FILE: launcher/Core/Actions/UnityWorkspaceActions.cs
// WHAT: Validate a new Unity workspace destination, stage the asset export and template, and publish them together.
// ROLE: Actions
// TALKS TO: launcher/Core/Actions/AssetExtractActions.cs, launcher/Core/Actions/AssetExtractRun.cs, launcher/Core/Actions/InstallActions.cs, launcher/Core/Rules/ExtractPlanRules.cs, launcher/Core/Connections/AndroidUnityAssetsConnection.cs, launcher/Core/Connections/ZipArchiveConnection.cs, launcher/Core/Connections/ExtractOutputConnection.cs, launcher/Core/Connections/UnityWorkspaceConnection.cs, launcher/Core/Shapes/UnityWorkspaceArguments.cs, launcher/Core/Shapes/UnityWorkspaceExport.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/AssetExtraction.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/ExistingFilePolicy.cs, launcher/Core/Shapes/ExtractArguments.cs, launcher/Core/Shapes/ExtractManifest.cs, launcher/Core/Shapes/Install.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Rules/UnityAssetBrowserRules.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

public static class UnityWorkspaceActions
{
    public const string WorkspaceKey = "workspace";
    private const string MissingOutput = "Choose a new workspace folder with an absolute path and an existing parent.";
    private const string OutputExists = "The Unity workspace destination already exists. Choose a new folder name.";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static ActionResult Export(UnityWorkspaceArguments arguments, IProgress<ProgressLine>? progress, CancellationToken cancellation)
    {
        string? output = UnityWorkspaceConnection.Destination(arguments.Output, arguments.Name);
        if (output is null || UnityWorkspaceConnection.Exists(output))
        {
            return ActionResult.Failure(ErrorCode.InvalidArgument, output is null ? MissingOutput : OutputExists);
        }
        string destination = ExtractOutputConnection.FinalPath(output);
        if (arguments.Apk is not null || arguments.Obb is not null)
        {
            return ExportAndroid(arguments, output, destination, progress, cancellation);
        }
        ActionResult detected = InstallActions.Detect(arguments.Path);
        if (!detected.Ok)
        {
            return detected;
        }
        string install = ((Install)detected.Data![InstallActions.InstallKey]!).Folder;
        string? problem = AssetExtractActions.FolderProblem(output, destination, install);
        return problem is null ? ExportLocked(destination, (_, assets) =>
            AssetExtractActions.Extract(new ExtractArguments(Path: install, Output: assets), progress, cancellation), progress, cancellation)
            : Invalid(problem);
    }

    private static ActionResult ExportAndroid(UnityWorkspaceArguments arguments, string output, string destination,
        IProgress<ProgressLine>? progress, CancellationToken cancellation)
    {
        if (arguments.Path is not null)
        {
            return Invalid("Choose either a Windows install or an Android APK for the workspace.");
        }
        string? apk = ExistingArchive(arguments.Apk);
        string? obb = ExistingArchive(arguments.Obb);
        if (apk is null || (arguments.Obb is not null && obb is null) || string.Equals(apk, obb, StringComparison.OrdinalIgnoreCase))
        {
            return Invalid("Choose an existing Android APK and, if needed, a separate OBB.");
        }
        ActionResult detected = InstallActions.Detect(null);
        string protectedSource = detected.Ok ? ((Install)detected.Data![InstallActions.InstallKey]!).Folder : apk;
        string? problem = AssetExtractActions.FolderProblem(output, destination, protectedSource);
        return problem is null ? ExportLocked(destination, (staging, assets) =>
            ExtractAndroid(staging, assets, apk, obb, progress, cancellation), progress, cancellation) : Invalid(problem);
    }

    private static string? ExistingArchive(string? path) =>
        path is not null && ZipArchiveConnection.FullPathOf(path) is string full && ZipArchiveConnection.IsFile(full) ? full : null;

    private static ActionResult ExtractAndroid(string staging, string assets, string apk, string? obb,
        IProgress<ProgressLine>? progress, CancellationToken cancellation)
    {
        string source = AndroidUnityAssetsConnection.SourceFolder(staging);
        try
        {
            (IReadOnlyList<string>? names, string? problem) = AndroidUnityAssetsConnection.Stage(apk, obb, source, progress, cancellation);
            if (names is null)
            {
                return ActionResult.Failure(ErrorCode.AssetFileUnreadable, problem!);
            }
            var extraction = new AssetExtractRun("", source, assets, ExtractPlanRules.Kinds(null), ExistingFilePolicy.Skip,
                progress, cancellation, platform: "android");
            ActionResult result = extraction.Execute(names);
            UnityWorkspaceConnection.RemoveStaging(source);
            return result.Ok && UnityWorkspaceConnection.Exists(source)
                ? Failed("Could not remove the staged Android containers.") : result;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            return Cancelled();
        }
    }

    private static ActionResult ExportLocked(string destination, Func<string, string, ActionResult> extract,
        IProgress<ProgressLine>? progress, CancellationToken cancellation)
    {
        using IDisposable? outputLock = ExtractOutputConnection.HoldLock(destination);
        if (outputLock is null)
        {
            return ActionResult.Failure(ErrorCode.OperationInProgress, "Another export is using this workspace folder.");
        }
        if (cancellation.IsCancellationRequested)
        {
            return Cancelled();
        }
        if (UnityWorkspaceConnection.Exists(destination))
        {
            return ActionResult.Failure(ErrorCode.InvalidArgument, OutputExists);
        }
        string? staging = UnityWorkspaceConnection.CreateStaging(destination);
        if (staging is null)
        {
            return Failed("Could not create the workspace staging folder.");
        }
        try
        {
            return ExportStaged(staging, destination, extract, progress, cancellation);
        }
        finally
        {
            UnityWorkspaceConnection.RemoveStaging(staging);
        }
    }

    private static ActionResult ExportStaged(string staging, string destination, Func<string, string, ActionResult> extract,
        IProgress<ProgressLine>? progress, CancellationToken cancellation)
    {
        string? problem = UnityWorkspaceConnection.WriteTemplate(staging);
        if (problem is not null)
        {
            return Failed(problem);
        }
        string assets = UnityWorkspaceConnection.SourceAssets(staging);
        ActionResult extraction = extract(staging, assets);
        if (!extraction.Ok)
        {
            return extraction;
        }
        return IndexAndPublish(staging, assets, destination, (AssetExtraction)extraction.Data![AssetExtractActions.ExtractionKey]!, progress, cancellation);
    }

    private static ActionResult IndexAndPublish(string staging, string assets, string destination, AssetExtraction extraction,
        IProgress<ProgressLine>? progress, CancellationToken cancellation)
    {
        ExtractManifest? index = ExtractOutputConnection.ReadManifest(assets, ExtractPlanRules.ManifestFileName);
        if (index is null || index.Items.Count == 0)
        {
            return Failed("The source install did not provide any exportable assets.");
        }
        progress?.Report(new ProgressLine("Indexing the Unity workspace", 0, index.Items.Count));
        var (relocated, problem) = UnityWorkspaceConnection.WriteAssetIndex(staging, assets, index, ExtractPlanRules.ManifestFileName, cancellation);
        if (cancellation.IsCancellationRequested)
        {
            return Cancelled();
        }
        problem ??= WriteAssetBrowser(staging, relocated!);
        if (cancellation.IsCancellationRequested) return Cancelled();
        problem ??= UnityWorkspaceConnection.Publish(staging, destination);
        if (problem is not null)
        {
            return Failed(problem);
        }
        progress?.Report(new ProgressLine("Unity workspace ready", index.Items.Count, index.Items.Count));
        var result = new UnityWorkspaceExport(destination, UnityWorkspaceConnection.IndexPath(destination), UnityWorkspaceConnection.EditorVersion,
            index.Items.Count, extraction.Problems, extraction.ProblemCount, UnityWorkspaceConnection.BrowserPath(destination));
        return ActionResult.Success(new Dictionary<string, object?> { [WorkspaceKey] = result });
    }

    private static string? WriteAssetBrowser(string staging, ExtractManifest index)
    {
        string? template = UnityWorkspaceConnection.ReadAssetBrowserTemplate();
        string? html = template is null ? null : UnityAssetBrowserRules.Render(template, index);
        return html is null ? "The launcher is missing its asset browser template."
            : UnityWorkspaceConnection.WriteAssetBrowser(staging, html);
    }

    private static ActionResult Failed(string problem) => ActionResult.Failure(ErrorCode.ExtractWriteFailed, problem);
    private static ActionResult Invalid(string problem) => ActionResult.Failure(ErrorCode.InvalidArgument, problem);
    private static ActionResult Cancelled() => ActionResult.Failure(ErrorCode.Cancelled, "Unity workspace export was cancelled.");

    // ===== 3. RUN: what executes when this file is used =====
    // Called by Tools and the CLI.
}
