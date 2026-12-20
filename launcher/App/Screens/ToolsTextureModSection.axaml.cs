// FILE: launcher/App/Screens/ToolsTextureModSection.axaml.cs
// WHAT: Prepare an Android texture ZIP or install a Windows texture mod from edited local workspace PNGs.
// ROLE: Screens
// TALKS TO: launcher/App/Screens/ToolsTextureModSection.axaml, launcher/App/Screens/ToolsWording.cs, launcher/App/Design/SegmentedControl.cs, launcher/Core/Actions/AndroidTexturePackageActions.cs, launcher/Core/Actions/WindowsTextureModActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/AndroidTexturePackage.cs, launcher/Core/Shapes/AndroidTexturePackageArguments.cs, launcher/Core/Shapes/WindowsTextureModArguments.cs, launcher/Core/Shapes/WindowsTextureModInstall.cs, launcher/Core/Shapes/Install.cs, launcher/Core/Shapes/ProgressLine.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using EEH.Core.Actions;
using EEH.Core.Shapes;

namespace EEH.Launcher.Screens;

public partial class ToolsTextureModSection : UserControl
{
    private string? workspace;
    private CancellationTokenSource? active;
    private bool choosingOutput;
    private bool hasInstall;
    private bool IsWindows => PlatformPicker.SelectedKey == "windows";
    public Func<TopLevel?, Task<string?>> PickWorkspaceAction { get; set; } = PickWorkspace;
    public Func<TopLevel?, Task<string?>> PickOutputAction { get; set; } = PickOutput;
    public Func<AndroidTexturePackageArguments, IProgress<ProgressLine>, CancellationToken, ActionResult> PackageAction { get; set; } =
        AndroidTexturePackageActions.Create;
    public Func<WindowsTextureModArguments, IProgress<ProgressLine>, CancellationToken, ActionResult> WindowsAction { get; set; } =
        WindowsTextureModActions.Install;
    public Task LastPackaging { get; private set; } = Task.CompletedTask;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public ToolsTextureModSection()
    {
        InitializeComponent();
        PlatformPicker.AddSegment("android", "Android ZIP", null);
        PlatformPicker.AddSegment("windows", "Windows local mod", null);
        PlatformPicker.SelectionChanged += (_, _) => RefreshControls();
        ChooseWorkspace.Click += async (_, _) => await ChooseWorkspaceAsync();
        ModName.TextChanged += (_, _) => RefreshControls();
        ModId.TextChanged += (_, _) => RefreshControls();
        ModVersion.TextChanged += (_, _) => RefreshControls();
        CreateButton.Click += async (_, _) => await (LastPackaging = CreateAsync());
        CancelButton.Click += (_, _) => Cancel();
        RefreshControls();
    }

    public void SetInstallAvailable(bool found)
    {
        hasInstall = found;
        RefreshControls();
    }

    private static async Task<string?> PickWorkspace(TopLevel? window)
    {
        if (window?.StorageProvider is not { CanPickFolder: true } storage) return null;
        var selected = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Choose an exported Unity workspace" });
        return selected.FirstOrDefault()?.TryGetLocalPath();
    }

    private static async Task<string?> PickOutput(TopLevel? window)
    {
        if (window?.StorageProvider is not { CanSave: true } storage) return null;
        var selected = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Choose a new texture mod ZIP",
            SuggestedFileName = "texture-mod.zip",
            DefaultExtension = "zip",
            FileTypeChoices = [new FilePickerFileType("Mod ZIP") { Patterns = ["*.zip"] }],
        });
        return selected?.TryGetLocalPath();
    }

    private async Task ChooseWorkspaceAsync()
    {
        if (await PickWorkspaceAction(TopLevel.GetTopLevel(this)) is string chosen)
        {
            workspace = chosen;
            RefreshControls();
        }
    }

    private async Task CreateAsync()
    {
        if (workspace is null || active is not null || choosingOutput || (IsWindows && !hasInstall)) return;
        if (IsWindows)
        {
            await RunAsync(true, null);
            return;
        }
        choosingOutput = true;
        RefreshControls();
        string? output = await PickOutputAction(TopLevel.GetTopLevel(this));
        choosingOutput = false;
        if (output is null) { RefreshControls(); return; }
        await RunAsync(false, output);
    }

    private async Task RunAsync(bool windows, string? output)
    {
        var arguments = new AndroidTexturePackageArguments(workspace, output, ModId.Text, ModName.Text, ModVersion.Text);
        var local = new WindowsTextureModArguments(workspace, null, ModId.Text, ModName.Text, ModVersion.Text);
        using var cancellation = new CancellationTokenSource();
        active = cancellation;
        PackageProgress.Value = 0;
        ShowStatus("Checking workspace textures…");
        RefreshControls();
        var progress = new Progress<ProgressLine>(line => UpdateProgress(cancellation, line));
        ActionResult result = await Task.Run(() => ActionResult.Guarded(
            () => windows ? WindowsAction(local, progress, cancellation.Token) : PackageAction(arguments, progress, cancellation.Token),
            problem => $"Texture mod preparation stopped. {problem}"));
        active = null;
        ShowStatus(ResultText(result));
        RefreshControls();
    }

    private static string ResultText(ActionResult result)
    {
        if (result.Data?.GetValueOrDefault(WindowsTextureModActions.InstallKey) is WindowsTextureModInstall local)
            return $"Installed a local mod with {local.TextureCount:N0} edited texture(s) in {local.ContainerCount:N0} container(s). Enable it from Mods.";
        if (result.Data?.GetValueOrDefault(AndroidTexturePackageActions.PackageKey) is AndroidTexturePackage package)
            return $"Created {package.TextureCount:N0} edited texture(s). Install the ZIP from Mods. {package.Output}";
        return result.Error?.Message ?? "Texture mod preparation stopped.";
    }

    private void Cancel()
    {
        active?.Cancel();
        RefreshControls();
        ShowStatus("Cancelling texture mod preparation…");
    }

    private void UpdateProgress(CancellationTokenSource run, ProgressLine line)
    {
        if (!ReferenceEquals(active, run) || run.IsCancellationRequested) return;
        ShowStatus(ToolsWording.Progress(line));
        PackageProgress.Value = line.Total == 0 ? 0 : 100.0 * line.Done / line.Total;
    }

    private void RefreshControls()
    {
        bool available = active is null && !choosingOutput;
        PlatformPicker.IsEnabled = ChooseWorkspace.IsEnabled = ModName.IsEnabled = ModId.IsEnabled = ModVersion.IsEnabled = available;
        WorkspaceLine.Text = workspace ?? "Choose an exported Unity workspace.";
        Instructions.Text = IsWindows
            ? "Prepare a mod in your local store using the matching Windows installation. The later mod wins when two mods edit the same container."
            : "Package edited PNGs from an Android Unity workspace at their original dimensions. Install the new ZIP from Mods.";
        if (IsWindows && !hasInstall) Instructions.Text += " Select a Windows installation in Home first.";
        CreateButton.Content = IsWindows ? "Install local Windows mod" : "Create mod ZIP…";
        CreateButton.IsEnabled = available && (!IsWindows || hasInstall) && workspace is not null && !string.IsNullOrWhiteSpace(ModName.Text) &&
            !string.IsNullOrWhiteSpace(ModId.Text) && !string.IsNullOrWhiteSpace(ModVersion.Text);
        PackageProgress.IsVisible = CancelButton.IsVisible = active is not null;
        CancelButton.IsEnabled = active?.IsCancellationRequested == false;
    }

    private void ShowStatus(string message)
    {
        Status.Text = message;
        Status.IsVisible = true;
    }

    // ===== 3. RUN: what executes when this file is used =====
    // Hosted in ToolsScreen.
}
