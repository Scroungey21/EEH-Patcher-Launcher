// FILE: launcher/App/Screens/ToolsScreen.axaml.cs
// WHAT: The Tools screen's behaviour as far as Phase 9a builds it (BUILD_PROMPT 5.6): reads sdk-status off the UI thread when the screen opens and shows the Android platform-tools row (found on PATH or chosen in Tools, with its path and version, or not found and what it is needed for); "Choose adb.exe…" opens the system picker and remembers the file only when it answers as adb (settings.json adbPath), then reads the status again; "Set up" asks the core to open Google's platform-tools page in the browser. Nothing is ever downloaded.
// ROLE: Screens
// TALKS TO: launcher/App/Screens/ToolsScreen.axaml, launcher/Core/Actions/ToolsActions.cs, launcher/Core/Actions/AndroidActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/SdkTool.cs, launcher/Core/Shapes/SdkToolOrigin.cs, launcher/App/Design/PanelItem.cs, launcher/App/Screens/ToolsExtractSection.axaml, launcher/App/Screens/ToolsExtractSection.axaml.cs, launcher/App/Screens/ToolsViewerSection.axaml, launcher/App/Screens/ToolsViewerSection.axaml.cs, launcher/App/Screens/ToolsWording.cs, launcher/Core/Actions/InstallActions.cs, launcher/Core/Shapes/LauncherSettings.cs, launcher/Core/Shapes/SdkStatusArguments.cs, launcher/App/Screens/ToolsUnitySection.axaml, launcher/App/Screens/ToolsUnitySection.axaml.cs, launcher/App/Screens/ToolsTextureModSection.axaml, launcher/App/Screens/ToolsTextureModSection.axaml.cs
// EDIT HERE: the sentences are the constants in SETUP; every action (and the picker) is a settable Func, so the headless tests never run adb, write settings.json or open a page.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using EEH.Core.Actions;
using EEH.Core.Shapes;
using EEH.Launcher.Design;

namespace EEH.Launcher.Screens;

public partial class ToolsScreen : UserControl
{
    public const string CheckingLine = "Looking for adb…";
    public const string MissingLine = "Not found. Needed to import the Android build from a phone over USB.";
    public const string RememberedLine = "adb.exe is remembered; Tools and the phone import use it when PATH has none.";
    public const string PageLine = "The platform-tools page opened in your browser. Install it yourself, then come back to Tools.";
    private const string FoundOnPathFormat = "Found on PATH: {0}. {1}";
    private const string ChosenFormat = "Chosen in Tools: {0}. {1}";
    private const string GivenFormat = "Given: {0}. {1}";
    private const string PickerTitle = "Choose adb.exe";
    private const string PickerKind = "adb.exe";
    private const string OkClass = "ok";
    private const string WarnClass = "warn";
    private const string StoppedFormat = "Tools stopped: {0}";

    private int loadGeneration;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public ToolsScreen()
    {
        InitializeComponent();
        AdbLine.Text = CheckingLine;
        ChooseButton.Click += (_, _) => LastChoice = ChooseAdbAsync();
        SetUpButton.Click += (_, _) => LastSetUp = OpenSetUpAsync();
        CheckAgain.Click += (_, _) => Loading = RunRefreshAsync();
        Extraction.FolderChanged += Viewer.LoadAsync;
    }

    // The actions; the headless tests replace each one. They run on a worker thread (the picker on the UI thread).
    public Func<ActionResult> SdkStatusAction { get; set; } = () => ToolsActions.SdkStatus(new SdkStatusArguments());

    public Func<LauncherSettings> ExtractChoicesAction { get; set; } = ToolsActions.ExtractChoices;

    public Func<ActionResult> DetectAction { get; set; } = () => InstallActions.Detect(null);

    public Func<string, ActionResult> OpenSdkPageAction { get; set; } = ToolsActions.OpenSetUpPage;

    public Func<string, ActionResult> RememberAdbAction { get; set; } = AndroidActions.RememberAdb;

    public Func<ActionResult> OpenSetupPageAction { get; set; } = ToolsActions.OpenPlatformToolsPage;

    public Func<TopLevel?, Task<string?>> PickAdbAction { get; set; } = PickAdb;

    // The last read, choice and Set up started here (the headless tests wait for them).
    public Task Loading { get; private set; } = Task.CompletedTask;

    public Task LastChoice { get; private set; } = Task.CompletedTask;

    public Task LastSetUp { get; private set; } = Task.CompletedTask;

    public string AdbText => AdbLine.Text ?? string.Empty;

    public string StatusLine => ToolsStatus.IsVisible ? ToolsStatus.Text ?? string.Empty : string.Empty;

    public bool AdbFound => AdbIcon.Classes.Contains(OkClass);

    public Button Choose => ChooseButton;

    public Button SetUp => SetUpButton;

    // "Found on PATH: C:\...\adb.exe. Android Debug Bridge version 1.0.41", "Chosen in Tools: ...", or the missing line.
    public static string LineOf(SdkTool tool)
    {
        if (!tool.Found)
        {
            return MissingLine;
        }
        string format = tool.Origin switch { SdkToolOrigin.Settings => ChosenFormat, SdkToolOrigin.Argument => GivenFormat, _ => FoundOnPathFormat };
        return string.Format(CultureInfo.InvariantCulture, format, tool.Path, tool.Version);
    }

    // Reads sdk-status (the stage calls it when the screen opens); only the newest read is shown.
    public Task RefreshAsync() => Loading = Task.WhenAll(RunRefreshAsync(), RefreshExtraction());

    private async Task RefreshExtraction()
    {
        var state = await Task.Run(() => (ExtractChoicesAction(), ActionResult.Guarded(DetectAction, Stopped).Ok));
        UnityExport.SetInstallAvailable(state.Ok);
        TextureMod.SetInstallAvailable(state.Ok);
        await Extraction.LoadAsync(state.Item1, state.Ok);
    }

    private async Task RunRefreshAsync()
    {
        int mine = ++loadGeneration;
        var status = SdkStatusAction;
        CheckAgain.IsEnabled = false;
        ActionResult result = await Task.Run(() => ActionResult.Guarded(status, Stopped));
        if (mine != loadGeneration)
        {
            return;
        }
        CheckAgain.IsEnabled = true;
        var tools = result.Data?.GetValueOrDefault(ToolsActions.SdksKey) as IReadOnlyList<SdkTool> ?? [];
        var tool = tools.FirstOrDefault(tool => tool.Id == "android-platform-tools");
        AdbLine.Text = tool is null ? result.Error?.Message ?? MissingLine : LineOf(tool);
        AdbIcon.Classes.Set(OkClass, tool?.Found == true);
        AdbIcon.Classes.Set(WarnClass, tool?.Found != true);
        RenderSdkRows(tools);
    }

    private void RenderSdkRows(IReadOnlyList<SdkTool> tools)
    {
        BuildSdkRows.Children.Clear();
        ApktoolRow.Children.Clear();
        foreach (SdkTool tool in tools.Where(tool => tool.Id != "android-platform-tools"))
        {
            Button setup = PanelItem.Action("Set up", $"Open the {tool.Name} setup page in your browser", false);
            setup.Click += async (_, _) => await OpenSdkPage(tool);
            var row = PanelItem.Build(PanelItem.Icon(this, "IconGear", tool.Found ? OkClass : WarnClass),
                tool.Name, ToolsWording.SdkDetails(tool), setup);
            if (row.Child is Grid grid && grid.Children.OfType<StackPanel>().FirstOrDefault() is { } words &&
                words.Children.LastOrDefault() is TextBlock details)
            {
                details.TextWrapping = TextWrapping.Wrap;
            }
            (tool.Id == "apktool" ? ApktoolRow : BuildSdkRows).Children.Add(row);
        }
    }

    private async Task OpenSdkPage(SdkTool tool)
    {
        ActionResult result = await Task.Run(() => ActionResult.Guarded(() => OpenSdkPageAction(tool.Id), Stopped));
        ShowStatus(result.Ok ? $"The {tool.Name} page opened in your browser. After setup, press Check again." : result.Error?.Message ?? "");
    }

    // Choose adb.exe: the picker, then RememberAdb (it refuses a file that does not answer as adb), then the status again.
    private async Task ChooseAdbAsync()
    {
        string? path = await PickAdbAction(TopLevel.GetTopLevel(this));
        if (path is null)
        {
            return;
        }
        ChooseButton.IsEnabled = false;
        var remember = RememberAdbAction;
        ActionResult result = await Task.Run(() => ActionResult.Guarded(() => remember(path), Stopped));
        ChooseButton.IsEnabled = true;
        ShowStatus(result.Ok ? RememberedLine : result.Error?.Message ?? string.Empty);
        await RunRefreshAsync();
    }

    private async Task OpenSetUpAsync()
    {
        var open = OpenSetupPageAction;
        ActionResult result = await Task.Run(() => ActionResult.Guarded(open, Stopped));
        ShowStatus(result.Ok ? PageLine : result.Error?.Message ?? string.Empty);
    }

    private void ShowStatus(string line)
    {
        ToolsStatus.Text = line;
        ToolsStatus.IsVisible = line.Length > 0;
    }

    private static string Stopped(string problem) => string.Format(CultureInfo.InvariantCulture, StoppedFormat, problem);

    // The system picker for adb.exe; the local path only (TryGetLocalPath). Also the Android import sheet's (Choose adb.exe when adb is missing).
    public static async Task<string?> PickAdb(TopLevel? top)
    {
        if (top?.StorageProvider is not { CanOpen: true } storage)
        {
            return null;
        }
        var options = new FilePickerOpenOptions
        {
            Title = PickerTitle, AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(PickerKind) { Patterns = [PickerKind] }],
        };
        IReadOnlyList<IStorageFile> files = await storage.OpenFilePickerAsync(options);
        return files.Count == 0 ? null : files[0].TryGetLocalPath();
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: the stage, launcher/App/MainWindow.axaml.cs, hosts the screen and calls RefreshAsync when Tools opens)
}
