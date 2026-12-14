// FILE: launcher/Core/Actions/AssetExtractActions.cs
// WHAT: Runs a cancellable read-only asset extraction and records the files it writes.
// ROLE: Actions
// TALKS TO: launcher/Core/Actions/AssetExtractRun.cs, launcher/Core/Actions/InstallActions.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/ExtractOutputConnection.cs, launcher/Core/Connections/GameFolderConnection.cs, launcher/Core/Connections/UnityAssetFileConnection.cs, launcher/Core/Rules/ExtractOutputRules.cs, launcher/Core/Rules/ExtractPlanRules.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/AssetKind.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/ExistingFilePolicy.cs, launcher/Core/Shapes/ExtractArguments.cs, launcher/Core/Shapes/Install.cs, launcher/Core/Shapes/ProgressLine.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

public static class AssetExtractActions
{
    public const string ExtractionKey = "extraction";
    private const string ManifestName = ExtractPlanRules.ManifestFileName;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static ActionResult Extract(ExtractArguments arguments, IProgress<ProgressLine>? progress, CancellationToken cancellation)
    {
        string? folder = ExtractOutputConnection.FullFolder(arguments.Output ?? "");
        IReadOnlyList<AssetKind> kinds = ExtractPlanRules.Kinds(arguments.Kinds);
        if (folder is null || kinds.Count == 0 || arguments.Sources is { Count: 0 })
        {
            return Invalid("Choose an absolute output folder and at least one asset kind and source.");
        }
        ActionResult detected = InstallActions.Detect(arguments.Path);
        if (!detected.Ok)
        {
            return detected;
        }
        var install = (Install)detected.Data![InstallActions.InstallKey]!;
        string final = ExtractOutputConnection.FinalPath(folder);
        string? problem = FolderProblem(folder, final, install.Folder);
        return problem is null ? RunLocked(arguments, kinds, install.Folder, final, progress, cancellation) : Invalid(problem);
    }

    internal static string? FolderProblem(string folder, string final, string install)
    {
        string data = DataFolderConnection.Root;
        string program = ExtractOutputConnection.ProgramFolder;
        return ExtractOutputRules.Problem(folder, final, install, ExtractOutputConnection.FinalPath(install), data, program)
            ?? ExtractOutputRules.Problem(final, final, install, ExtractOutputConnection.FinalPath(install),
                ExtractOutputConnection.FinalPath(data), ExtractOutputConnection.FinalPath(program))
            ?? (ExtractOutputConnection.ParentExists(final) ? null : "The output folder's parent must exist.");
    }

    private static ActionResult RunLocked(ExtractArguments arguments, IReadOnlyList<AssetKind> kinds, string install, string folder,
        IProgress<ProgressLine>? progress, CancellationToken cancellation)
    {
        string data = GameFolderConnection.DataFolder(install);
        IReadOnlyList<string> available = UnityAssetFileConnection.GameAssetFiles(data);
        IReadOnlyList<string> unknown = ExtractPlanRules.UnknownSources(arguments.Sources, available);
        if (unknown.Count > 0)
        {
            return Invalid($"Unknown asset sources: {string.Join(", ", unknown)}.");
        }
        using IDisposable? held = ExtractOutputConnection.HoldLock(folder);
        if (held is null)
        {
            return ActionResult.Failure(ErrorCode.OperationInProgress, "Another extraction is using this output folder.");
        }
        var run = new AssetExtractRun(install, data, folder, kinds, arguments.Existing ?? ExistingFilePolicy.Skip, progress, cancellation);
        return run.Execute(available.Where(name => arguments.Sources is null || arguments.Sources.Contains(name)).ToArray());
    }

    private static ActionResult Invalid(string problem) => ActionResult.Failure(ErrorCode.InvalidArgument, problem);

    // ===== 3. RUN: what executes when this file is used =====
    // Called from the CLI and Tools.
}
