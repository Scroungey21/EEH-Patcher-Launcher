// FILE: launcher/Core/Actions/UnityWorkspaceAuditActions.cs
// WHAT: Compare indexed assets, their Unity GUIDs, and the project setup files in a user-selected workspace.
// ROLE: Actions
// TALKS TO: launcher/Core/Connections/ExtractOutputConnection.cs, launcher/Core/Connections/UnityWorkspaceConnection.cs, launcher/Core/Rules/UnityWorkspaceAuditRules.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/ExtractManifest.cs, launcher/Core/Shapes/ExtractedItem.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Shapes/UnityWorkspaceAuditArguments.cs, launcher/Core/Shapes/UnityWorkspaceAuditEntry.cs, launcher/Core/Shapes/UnityWorkspaceAuditReport.cs, launcher/Core/Shapes/UnityWorkspaceFileState.cs, launcher/Core/Shapes/UnityWorkspaceProjectFile.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

public static class UnityWorkspaceAuditActions
{
    public const string ReportKey = "workspaceAudit";
    private const string Step = "checking indexed assets";
    private const string ProjectStep = "checking project files";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static ActionResult Inspect(UnityWorkspaceAuditArguments arguments, IProgress<ProgressLine>? progress, CancellationToken cancellation)
    {
        if (cancellation.IsCancellationRequested) return Cancelled();
        if (ExtractOutputConnection.FullFolder(arguments.Workspace ?? "") is not string full)
            return Invalid("Choose an existing Unity workspace using its full folder path.");
        string workspace = ExtractOutputConnection.FinalPath(full);
        ExtractManifest? index = UnityWorkspaceConnection.ReadIndex(workspace, requireAllItems: true);
        if (index is null) return Invalid("The workspace asset index is missing or invalid.");
        if (UnityWorkspaceAuditRules.IndexProblem(index) is string problem) return Invalid(problem);
        return InspectIndex(workspace, index, progress, cancellation);
    }

    private static ActionResult InspectIndex(string workspace, ExtractManifest index, IProgress<ProgressLine>? progress, CancellationToken cancellation)
    {
        var content = Counts();
        var guids = Counts();
        var changes = new List<UnityWorkspaceAuditEntry>();
        progress?.Report(new ProgressLine(Step, 0, index.Items.Count));
        for (int position = 0; position < index.Items.Count; position++)
        {
            if (cancellation.IsCancellationRequested) return Cancelled();
            UnityWorkspaceAuditEntry entry = InspectAsset(workspace, index.Items[position], index.Platform);
            content[entry.ContentState]++;
            guids[entry.GuidState]++;
            if (entry.ContentState != UnityWorkspaceFileState.Unchanged || entry.GuidState != UnityWorkspaceFileState.Unchanged) changes.Add(entry);
            int done = position + 1;
            if (done % 32 == 0 || done == index.Items.Count) progress?.Report(new ProgressLine(Step, done, index.Items.Count));
        }
        IReadOnlyList<UnityWorkspaceProjectFile>? project = InspectProject(workspace, progress, cancellation);
        if (project is null || cancellation.IsCancellationRequested) return Cancelled();
        var report = new UnityWorkspaceAuditReport(workspace, index.Platform ?? "windows", index.Items.Count, content, guids, changes, project);
        return ActionResult.Success(new Dictionary<string, object?> { [ReportKey] = report });
    }

    private static IReadOnlyList<UnityWorkspaceProjectFile>? InspectProject(string workspace,
        IProgress<ProgressLine>? progress, CancellationToken cancellation)
    {
        if (cancellation.IsCancellationRequested) return null;
        IReadOnlyDictionary<string, string> baseline = UnityWorkspaceConnection.ProjectTemplateHashes();
        var files = new List<UnityWorkspaceProjectFile>(baseline.Count);
        progress?.Report(new ProgressLine(ProjectStep, 0, baseline.Count));
        foreach ((string path, string expected) in baseline)
        {
            if (cancellation.IsCancellationRequested) return null;
            string? hash = ExtractOutputConnection.ExistingSha256(workspace, path);
            files.Add(new UnityWorkspaceProjectFile(path, UnityWorkspaceAuditRules.Compare(hash, expected), expected,
                UnityWorkspaceAuditRules.IsHex(hash, 64) ? hash : null));
        }
        progress?.Report(new ProgressLine(ProjectStep, files.Count, baseline.Count));
        return files;
    }

    private static UnityWorkspaceAuditEntry InspectAsset(string workspace, ExtractedItem item, string? platform)
    {
        string? hash = ExtractOutputConnection.ExistingSha256(workspace, item.RelativePath);
        string expectedGuid = UnityWorkspaceConnection.ExpectedGuid(item, platform);
        string? guid = UnityWorkspaceConnection.ReadMetadataGuid(workspace, item.RelativePath);
        return new UnityWorkspaceAuditEntry(item.RelativePath, item.Kind, item.Source, item.PathId,
            UnityWorkspaceAuditRules.Compare(hash, item.Sha256), UnityWorkspaceAuditRules.Compare(guid, expectedGuid), item.Sha256,
            UnityWorkspaceAuditRules.IsHex(hash, 64) ? hash : null, expectedGuid, UnityWorkspaceAuditRules.IsHex(guid, 32) ? guid : null);
    }

    private static Dictionary<UnityWorkspaceFileState, int> Counts() => Enum.GetValues<UnityWorkspaceFileState>().ToDictionary(state => state, _ => 0);

    private static ActionResult Invalid(string problem) => ActionResult.Failure(ErrorCode.InvalidArgument, problem);

    private static ActionResult Cancelled() => ActionResult.Failure(ErrorCode.Cancelled, "Workspace inspection cancelled.");

    // ===== 3. RUN: what executes when this file is used =====
    // Used by Tools and eeh-core unity-audit.
}
