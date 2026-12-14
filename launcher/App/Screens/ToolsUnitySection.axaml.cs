// FILE: launcher/App/Screens/ToolsUnitySection.axaml.cs
// WHAT: Pick a workspace location, run the cancellable Unity export, and reveal the finished project folder.
// ROLE: Screens
// TALKS TO: launcher/App/Screens/ToolsUnitySection.axaml, launcher/App/Screens/ToolsWording.cs, launcher/Core/Actions/UnityWorkspaceActions.cs, launcher/Core/Actions/AssetViewerActions.cs, launcher/Core/Shapes/UnityWorkspaceArguments.cs, launcher/Core/Shapes/UnityWorkspaceExport.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Shapes/ActionResult.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using EEH.Core.Actions;
using EEH.Core.Shapes;

namespace EEH.Launcher.Screens;

public partial class ToolsUnitySection : UserControl
{
    private string? parent;
    private string? exportedFolder;
    private bool hasInstall;
    private CancellationTokenSource? active;

    public Func<UnityWorkspaceArguments, IProgress<ProgressLine>, CancellationToken, ActionResult> ExportAction { get; set; } = UnityWorkspaceActions.Export;
    public Func<TopLevel?, Task<string?>> PickFolderAction { get; set; } = PickFolder;
    public Func<string, bool> RevealAction { get; set; } = path => AssetViewerActions.ShowExtracted(path);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public ToolsUnitySection()
    {
        InitializeComponent();
        ChooseFolder.Click += async (_, _) => await ChooseAsync();
        WorkspaceName.TextChanged += (_, _) => RefreshControls();
        ExportButton.Click += async (_, _) => await ExportAsync();
        CancelButton.Click += (_, _) => Cancel();
        ShowFolder.Click += async (_, _) => await RevealAsync();
    }

    public void SetInstallAvailable(bool found)
    {
        hasInstall = found;
        FolderLine.Text = found ? parent ?? "Choose where to create the project." : ToolsWording.NoInstall;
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

    private async Task ChooseAsync()
    {
        if (await PickFolderAction(TopLevel.GetTopLevel(this)) is string chosen)
        {
            parent = chosen;
            FolderLine.Text = chosen;
            RefreshControls();
        }
    }

    private async Task ExportAsync()
    {
        using var cancellation = new CancellationTokenSource();
        var arguments = new UnityWorkspaceArguments(Output: parent, Name: WorkspaceName.Text?.Trim() ?? "");
        active = cancellation;
        exportedFolder = null;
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

    private void Cancel()
    {
        active?.Cancel();
        CancelButton.IsEnabled = false;
        ShowStatus("Cancelling the workspace export…");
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
        ExportButton.IsEnabled = hasInstall && !running && parent is not null && !string.IsNullOrWhiteSpace(WorkspaceName.Text);
        ChooseFolder.IsEnabled = hasInstall && !running;
        WorkspaceName.IsEnabled = hasInstall && !running;
        CancelButton.IsVisible = running;
        CancelButton.IsEnabled = running && active?.IsCancellationRequested == false;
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
