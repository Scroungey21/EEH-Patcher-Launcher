// FILE: launcher/App/Screens/HomeAndroidSection.axaml.cs
// WHAT: Home's Android cluster behaviour (BUILD_PROMPT 5.1): "Choose APK file" opens the system file picker (an .apk filter) and hands the chosen path to apk-record off the UI thread, which only hashes and records it; the status line then names the file and the start of its SHA-256 and says the pipeline is not built yet. The record read at start-up shows the same line, so it survives a restart.
// ROLE: Screens
// TALKS TO: launcher/App/Screens/HomeAndroidSection.axaml, launcher/App/Screens/HomeAndroidWording.cs, launcher/Core/Actions/AndroidActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ApkArguments.cs, launcher/Core/Shapes/ApkRecord.cs
// EDIT HERE: the picker is a settable Func, so the headless tests never open a dialog; the sentences are in launcher/App/Screens/HomeAndroidWording.cs.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using EEH.Core.Actions;
using EEH.Core.Shapes;

namespace EEH.Launcher.Screens;

public partial class HomeAndroidSection : UserControl
{
    private const string PackageKind = "Android package";
    private const string PackagePattern = "*.apk";

    private bool choosing;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public HomeAndroidSection()
    {
        InitializeComponent();
        WaitingLine.Text = HomeAndroidWording.AndroidLine;
        ApkButton.Click += (_, _) => ChooseApkAsync();
    }

    // The actions; the headless tests replace each one. Record and read run on a worker thread, the picker on the UI thread.
    public Func<string, ActionResult> RecordApkAction { get; set; } = file => AndroidActions.RecordApk(new ApkArguments(file));

    public Func<ActionResult> ReadApkAction { get; set; } = AndroidActions.ReadApk;

    public Func<TopLevel?, Task<string?>> PickApkAction { get; set; } = PickApk;

    // The last choice started from the button (the headless tests wait for it).
    public Task LastChoice { get; private set; } = Task.CompletedTask;

    public string Line => WaitingLine.Text ?? string.Empty;

    public string StatusLine => ApkStatus.Text ?? string.Empty;

    public Task ChooseApkAsync() => LastChoice = RunChooseApkAsync();

    private async Task RunChooseApkAsync()
    {
        if (choosing)
        {
            return;
        }
        choosing = true;
        ApkButton.IsEnabled = false;
        string? file = await PickApkAction(TopLevel.GetTopLevel(this));
        if (file is not null)
        {
            ShowLine(HomeAndroidWording.ApkReadingLine);
            var record = RecordApkAction;
            Show(await Task.Run(() => ActionResult.Guarded(() => record(file), HomeAndroidWording.StoppedSentence)), showFailure: true);
        }
        ApkButton.IsEnabled = true;
        choosing = false;
    }

    // The APK recorded before (the stage calls it at start-up); nothing shows when none was recorded.
    public async Task LoadAsync()
    {
        var read = ReadApkAction;
        Show(await Task.Run(() => ActionResult.Guarded(read, HomeAndroidWording.StoppedSentence)), showFailure: false);
    }

    private void Show(ActionResult result, bool showFailure)
    {
        if (result.Ok && result.Data?.GetValueOrDefault(AndroidActions.ApkKey) is ApkRecord record)
        {
            ShowLine(HomeAndroidWording.ApkLine(record));
        }
        else if (!result.Ok && showFailure)
        {
            ShowLine(result.Error?.Message ?? HomeAndroidWording.NoResult);
        }
    }

    // A polite live region, hidden while empty.
    private void ShowLine(string line)
    {
        ApkStatus.IsVisible = line.Length > 0;
        ApkStatus.Text = line;
    }

    // The system picker; the path only (TryGetLocalPath), never a stream: the action reads the file.
    private static async Task<string?> PickApk(TopLevel? top)
    {
        if (top?.StorageProvider is not { CanOpen: true } storage)
        {
            return null;
        }
        var options = new FilePickerOpenOptions
        {
            Title = HomeAndroidWording.ApkPickerTitle, AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(PackageKind) { Patterns = [PackagePattern] }],
        };
        IReadOnlyList<IStorageFile> files = await storage.OpenFilePickerAsync(options);
        return files.Count == 0 ? null : files[0].TryGetLocalPath();
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: launcher/App/Screens/HomeScreen.axaml.cs hosts the cluster; launcher/App/App.axaml.cs calls LoadAsync at start-up through the Home screen)
}
