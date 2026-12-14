// FILE: launcher/App/Screens/ToolsExtractSection.axaml.cs
// WHAT: Runs extraction off the UI thread and shows progress, cancellation and results.
// ROLE: Screens
// TALKS TO: launcher/App/Design/PanelItem.cs, launcher/App/Design/SegmentedControl.cs, launcher/App/Design/SwitchControl.cs, launcher/App/Screens/ToolsExtractSection.axaml, launcher/App/Screens/ToolsWording.cs, launcher/Core/Actions/AssetExtractActions.cs, launcher/Core/Actions/AssetViewerActions.cs, launcher/Core/Actions/ToolsActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/AssetExtraction.cs, launcher/Core/Shapes/AssetKind.cs, launcher/Core/Shapes/ExistingFilePolicy.cs, launcher/Core/Shapes/ExtractArguments.cs, launcher/Core/Shapes/LauncherSettings.cs, launcher/Core/Shapes/ProgressLine.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using EEH.Core.Actions;
using EEH.Core.Shapes;
using EEH.Launcher.Design;

namespace EEH.Launcher.Screens;

public partial class ToolsExtractSection : UserControl
{
    private readonly Dictionary<AssetKind, SwitchControl> switches = [];
    private string? folder;
    private bool initialized;
    private bool installFound;
    private CancellationTokenSource? run;

    public Func<ExtractArguments, IProgress<ProgressLine>, CancellationToken, ActionResult> ExtractAction { get; set; } = AssetExtractActions.Extract;
    public Func<string?, IReadOnlyList<AssetKind>, ActionResult> RememberAction { get; set; } = ToolsActions.RememberExtractChoice;
    public Func<string, string?, bool> ShowAction { get; set; } = AssetViewerActions.ShowExtracted;
    public event Func<string?, Task>? FolderChanged;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public ToolsExtractSection()
    {
        InitializeComponent();
        SetupKinds();
        PolicyPicker.AddSegment("keep", "Keep", null);
        PolicyPicker.AddSegment("replace", "Replace unchanged", null);
        FolderLine.Text = ToolsWording.NoFolder;
        ChooseFolder.Click += async (_, _) => await PickFolder();
        ExtractButton.Click += async (_, _) => await ExtractAsync();
        CancelButton.Click += (_, _) => Cancel();
        OpenFolder.Click += async (_, _) => await ShowFolder();
    }

    private void SetupKinds()
    {
        foreach (var (kind, title, detail) in ToolsWording.ExtractKinds)
        {
            var control = new SwitchControl { IsChecked = true };
            AutomationProperties.SetName(control, title);
            control.IsCheckedChanged += async (_, _) => await KindsChanged();
            switches.Add(kind, control);
            KindRows.Children.Add(PanelItem.Build(PanelItem.Icon(this, "IconGear", null), title, detail, control));
        }
    }

    public async Task LoadAsync(LauncherSettings settings, bool found)
    {
        installFound = found;
        if (!initialized)
        {
            folder = settings.ExtractFolder;
            FolderLine.Text = folder ?? ToolsWording.NoFolder;
            foreach (var (kind, control) in switches)
            {
                control.IsChecked = settings.ExtractKinds?.Contains(kind) ?? true;
            }
            initialized = true;
        }
        UpdateButtons();
        await NotifyFolder();
    }

    private IReadOnlyList<AssetKind> SelectedKinds() =>
        switches.Where(entry => entry.Value.IsChecked == true).Select(entry => entry.Key).ToArray();

    private async Task PickFolder()
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { CanPickFolder: true } storage)
        {
            return;
        }
        var choices = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Choose extraction folder" });
        if (choices.FirstOrDefault()?.TryGetLocalPath() is not { } chosen)
        {
            return;
        }
        folder = chosen;
        FolderLine.Text = chosen;
        Problems.IsVisible = false;
        ResultLine.Text = "";
        UpdateButtons();
        await Remember();
        await NotifyFolder();
    }

    private async Task KindsChanged()
    {
        if (initialized && run is null)
        {
            UpdateButtons();
            await Remember();
        }
    }

    private async Task Remember()
    {
        string? path = folder;
        IReadOnlyList<AssetKind> kinds = SelectedKinds();
        var result = await Task.Run(() => ActionResult.Guarded(() => RememberAction(path, kinds), problem => problem));
        if (!result.Ok)
        {
            ResultLine.Text = result.Error?.Message;
        }
    }

    private Task NotifyFolder() => FolderChanged?.Invoke(folder) ?? Task.CompletedTask;

    private void UpdateButtons()
    {
        string? reason = !installFound ? ToolsWording.NoInstall
            : folder is null ? "Choose an output folder." : SelectedKinds().Count == 0 ? ToolsWording.NoKinds : null;
        ExtractButton.IsEnabled = run is null && reason is null;
        OpenFolder.IsEnabled = run is null && folder is not null;
        ChooseFolder.IsEnabled = run is null;
        KindRows.IsEnabled = run is null;
        PolicyPicker.IsEnabled = run is null;
        if (reason is not null)
        {
            ResultLine.Text = reason;
        }
        else if (ResultLine.Text is ToolsWording.NoInstall or ToolsWording.NoKinds or "Choose an output folder.")
        {
            ResultLine.Text = "";
        }
    }

    private async Task ExtractAsync()
    {
        if (run is not null || folder is null)
        {
            return;
        }
        using var cancellation = new CancellationTokenSource();
        run = cancellation;
        SetRunning(true);
        var args = new ExtractArguments(Output: folder, Kinds: SelectedKinds(),
            Existing: PolicyPicker.SelectedKey == "replace" ? ExistingFilePolicy.Replace : ExistingFilePolicy.Skip);
        var progress = new Progress<ProgressLine>(line => ShowProgress(cancellation, line));
        ActionResult result = await Task.Run(() => ActionResult.Guarded(() => ExtractAction(args, progress, cancellation.Token), problem => problem));
        run = null;
        SetRunning(false);
        ShowResult(result);
        await NotifyFolder();
    }

    private void SetRunning(bool running)
    {
        CancelButton.IsVisible = running;
        CancelButton.IsEnabled = running;
        ExtractProgress.IsVisible = running;
        Problems.IsVisible = false;
        OpenFolder.IsVisible = !running;
        ExtractButton.IsVisible = !running;
        ExtractProgress.Value = 0;
        UpdateButtons();
    }

    private void Cancel()
    {
        run?.Cancel();
        CancelButton.IsEnabled = false;
        ResultLine.Text = "Stopping extraction…";
    }

    private void ShowProgress(CancellationTokenSource cancellation, ProgressLine line)
    {
        if (ReferenceEquals(run, cancellation) && !cancellation.IsCancellationRequested)
        {
            ResultLine.Text = ToolsWording.Progress(line);
            ExtractProgress.Value = line.Total == 0 ? 100 : 100.0 * line.Done / line.Total;
        }
    }

    private void ShowResult(ActionResult result)
    {
        if (result.Data?.GetValueOrDefault(AssetExtractActions.ExtractionKey) is not AssetExtraction extraction)
        {
            ResultLine.Text = result.Error?.Message;
            return;
        }
        ResultLine.Text = string.Join(Environment.NewLine, extraction.Counts.Select(entry => ToolsWording.Counts(entry.Key, entry.Value)));
        Problems.IsExpanded = false;
        Problems.IsVisible = extraction.ProblemCount > 0;
        Problems.Header = $"Show problems ({extraction.ProblemCount})";
        ProblemLines.Text = string.Join(Environment.NewLine, extraction.Problems.Select(ToolsWording.Problem));
    }

    private async Task ShowFolder()
    {
        if (folder is { } path && !await Task.Run(() => ShowAction(path, null)))
        {
            ResultLine.Text = "The folder could not be opened.";
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // Loaded by the Tools screen.
}
