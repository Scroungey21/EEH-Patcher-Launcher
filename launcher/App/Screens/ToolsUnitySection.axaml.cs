// FILE: launcher/App/Screens/ToolsUnitySection.axaml.cs
// WHAT: Pick a Windows or Android source and workspace location, run the cancellable Unity export, and reveal the finished project folder.
// ROLE: Screens
// TALKS TO: launcher/App/Design/SegmentedControl.cs, launcher/App/Screens/ToolsUnitySection.axaml, launcher/App/Screens/ToolsWording.cs, launcher/Core/Actions/UnityWorkspaceActions.cs, launcher/Core/Actions/AssetViewerActions.cs, launcher/Core/Shapes/UnityWorkspaceArguments.cs, launcher/Core/Shapes/UnityWorkspaceExport.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Actions/UnityWorkspaceAuditActions.cs, launcher/Core/Shapes/UnityWorkspaceAuditArguments.cs, launcher/Core/Shapes/UnityWorkspaceAuditReport.cs, launcher/Core/Shapes/UnityWorkspaceFileState.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using EEH.Core.Actions;
using EEH.Core.Shapes;

namespace EEH.Launcher.Screens;

public partial class ToolsUnitySection : UserControl
{
    private string? parent;
    private string? apk;
    private string? obb;
    private string? exportedFolder;
    private bool hasInstall;
    private bool inspecting;
    private CancellationTokenSource? active;

    public Func<UnityWorkspaceArguments, IProgress<ProgressLine>, CancellationToken, ActionResult> ExportAction { get; set; } = UnityWorkspaceActions.Export;
    public Func<UnityWorkspaceAuditArguments, IProgress<ProgressLine>, CancellationToken, ActionResult> AuditAction { get; set; } = UnityWorkspaceAuditActions.Inspect;
    public Func<TopLevel?, Task<string?>> PickFolderAction { get; set; } = PickFolder;
    public Func<TopLevel?, Task<string?>> PickWorkspaceAction { get; set; } = PickWorkspace;
    public Func<TopLevel?, string, Task<string?>> PickPackageAction { get; set; } = PickPackage;
    public Func<string, bool> RevealAction { get; set; } = path => AssetViewerActions.ShowExtracted(path);
    public Task LastInspection { get; private set; } = Task.CompletedTask;
    private bool IsAndroid => SourcePicker.SelectedKey == "android";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public ToolsUnitySection()
    {
        InitializeComponent();
        SourcePicker.AddSegment("windows", "Windows install", null);
        SourcePicker.AddSegment("android", "Android package", null);
        SourcePicker.SelectionChanged += (_, _) => RefreshControls();
        ChooseApk.Click += async (_, _) => await ChoosePackageAsync("APK");
        ChooseObb.Click += async (_, _) => await ChoosePackageAsync("OBB");
        ClearObb.Click += (_, _) => { obb = null; RefreshControls(); };
        ChooseFolder.Click += async (_, _) => await ChooseAsync();
        WorkspaceName.TextChanged += (_, _) => RefreshControls();
        ExportButton.Click += async (_, _) => await ExportAsync();
        InspectButton.Click += async (_, _) => await (LastInspection = InspectAsync());
        CancelButton.Click += (_, _) => Cancel();
        ShowFolder.Click += async (_, _) => await RevealAsync();
        RefreshControls();
    }

    public void SetInstallAvailable(bool found)
    {
        hasInstall = found;
        RefreshControls();
    }

    private static async Task<string?> PickFolder(TopLevel? window)
    {
        if (window?.StorageProvider is not { CanPickFolder: true } storage)
        {
            return null;
        }
        var choices = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Choose the folder that will contain the Unity project" });
        return choices.FirstOrDefault()?.TryGetLocalPath();
    }

    private static async Task<string?> PickWorkspace(TopLevel? window)
    {
        if (window?.StorageProvider is not { CanPickFolder: true } storage) return null;
        var choices = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Choose an exported Unity workspace" });
        return choices.FirstOrDefault()?.TryGetLocalPath();
    }

    private async Task ChooseAsync()
    {
        if (await PickFolderAction(TopLevel.GetTopLevel(this)) is string chosen)
        {
            parent = chosen;
            RefreshControls();
        }
    }

    private static async Task<string?> PickPackage(TopLevel? window, string kind)
    {
        if (window?.StorageProvider is not { CanOpen: true } storage)
        {
            return null;
        }
        var choices = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = $"Choose the Android {kind}",
            FileTypeFilter = [new FilePickerFileType(kind) { Patterns = [$"*.{kind.ToLowerInvariant()}"] }],
        });
        return choices.FirstOrDefault()?.TryGetLocalPath();
    }

    private async Task ChoosePackageAsync(string kind)
    {
        if (await PickPackageAction(TopLevel.GetTopLevel(this), kind) is not string chosen)
        {
            return;
        }
        if (kind == "APK")
        {
            apk = chosen;
            obb = null;
        }
        else
        {
            obb = chosen;
        }
        RefreshControls();
    }

    private async Task ExportAsync()
    {
        using var cancellation = new CancellationTokenSource();
        var arguments = new UnityWorkspaceArguments(Output: parent, Name: WorkspaceName.Text?.Trim() ?? "",
            Apk: IsAndroid ? apk : null, Obb: IsAndroid ? obb : null);
        active = cancellation;
        exportedFolder = null;
        ShowChanges(null);
        ExportProgress.Value = 0;
        ShowStatus("Preparing the Unity workspace…");
        RefreshControls();
        var progress = new Progress<ProgressLine>(line => UpdateProgress(cancellation, line));
        ActionResult result = await Task.Run(() => ActionResult.Guarded(() => ExportAction(arguments, progress, cancellation.Token),
            problem => $"Unity export stopped. {problem}"));
        active = null;
        var workspace = result.Data?.GetValueOrDefault(UnityWorkspaceActions.WorkspaceKey) as UnityWorkspaceExport;
        exportedFolder = workspace?.OutputFolder;
        ShowStatus(workspace is null ? result.Error?.Message ?? "Unity export stopped." : ToolsWording.UnityWorkspaceReady(workspace));
        RefreshControls();
    }

    private async Task InspectAsync()
    {
        if (await PickWorkspaceAction(TopLevel.GetTopLevel(this)) is not string folder || active is not null) return;
        using var cancellation = new CancellationTokenSource();
        active = cancellation;
        inspecting = true;
        exportedFolder = null;
        ShowChanges(null);
        ExportProgress.Value = 0;
        ShowStatus("Inspecting the Unity workspace…");
        RefreshControls();
        var progress = new Progress<ProgressLine>(line => UpdateProgress(cancellation, line));
        ActionResult result = await Task.Run(() => ActionResult.Guarded(() => AuditAction(new(folder), progress, cancellation.Token),
            problem => $"Workspace inspection stopped. {problem}"));
        active = null;
        inspecting = false;
        var report = result.Data?.GetValueOrDefault(UnityWorkspaceAuditActions.ReportKey) as UnityWorkspaceAuditReport;
        exportedFolder = report?.WorkspaceFolder;
        ShowStatus(report is null ? result.Error?.Message ?? "Workspace inspection stopped." : ToolsWording.WorkspaceAuditReady(report));
        ShowChanges(report);
        RefreshControls();
    }

    private void ShowChanges(UnityWorkspaceAuditReport? report)
    {
        string[] rows = report is null ? [] : (report.ProjectFiles ?? [])
            .Where(file => file.State != UnityWorkspaceFileState.Unchanged)
            .Select(ToolsWording.WorkspaceProjectChange)
            .Concat(report.Changes.Select(ToolsWording.WorkspaceChange))
            .ToArray();
        AuditChanges.ItemsSource = rows;
        AuditChanges.IsVisible = rows.Length > 0;
    }

    private void Cancel()
    {
        active?.Cancel();
        CancelButton.IsEnabled = false;
        ShowStatus(inspecting ? "Cancelling the workspace inspection…" : "Cancelling the workspace export…");
    }

    private void UpdateProgress(CancellationTokenSource run, ProgressLine line)
    {
        if (ReferenceEquals(active, run) && !run.IsCancellationRequested)
        {
            ShowStatus(ToolsWording.Progress(line));
            ExportProgress.Value = line.Total == 0 ? 0 : 100.0 * line.Done / line.Total;
        }
    }

    private async Task RevealAsync()
    {
        if (exportedFolder is string path && !await Task.Run(() => RevealAction(path)))
        {
            ShowStatus($"Open the project folder in Unity Hub. {path}");
        }
    }

    private void RefreshControls()
    {
        bool running = active is not null;
        bool android = IsAndroid;
        bool canChooseDestination = (android || hasInstall) && !running;
        SourcePicker.IsEnabled = !running;
        AndroidFiles.IsVisible = android;
        ChooseApk.IsEnabled = !running;
        ChooseObb.IsEnabled = !running && apk is not null;
        ClearObb.IsVisible = obb is not null;
        ClearObb.IsEnabled = !running;
        ApkLine.Text = apk ?? "Choose a standalone APK or a base APK.";
        ObbLine.Text = obb ?? "For a base APK that needs expansion data, choose its matching OBB.";
        FolderLine.Text = !android && !hasInstall ? ToolsWording.NoInstall : parent ?? "Choose where to create the project.";
        ExportButton.IsEnabled = (android ? apk is not null : hasInstall) && canChooseDestination &&
            parent is not null && !string.IsNullOrWhiteSpace(WorkspaceName.Text);
        ChooseFolder.IsEnabled = canChooseDestination;
        WorkspaceName.IsEnabled = canChooseDestination;
        InspectButton.IsEnabled = !running;
        CancelButton.IsVisible = running;
        CancelButton.IsEnabled = running && active?.IsCancellationRequested == false;
        CancelButton.Content = inspecting ? "Cancel inspection" : "Cancel export";
        ExportProgress.IsVisible = running;
        ShowFolder.IsVisible = !running && exportedFolder is not null;
    }

    private void ShowStatus(string text)
    {
        Status.Text = text;
        Status.IsVisible = true;
    }

    // ===== 3. RUN: what executes when this file is used =====
    // Hosted in ToolsScreen.
}
