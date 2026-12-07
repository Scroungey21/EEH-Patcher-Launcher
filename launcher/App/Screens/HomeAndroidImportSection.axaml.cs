// FILE: launcher/App/Screens/HomeAndroidImportSection.axaml.cs
// WHAT: The Android import sheet's content (BUILD_PROMPT 5.1, 5.1.1): the five sources as choice rows (each keeps what was typed for it; one Tab stop, Up and Down move and choose), the path field with Browse (the system picker: an .apk or .xapk, several .apk and .obb files that are added to the list, or a folder; only the local path is taken), the phone source (android-devices off the UI thread when Phone is chosen or Refresh is pressed: the adb line with the reason no phone is ready, Choose adb.exe when adb is missing, one row per phone, the first ready one chosen), the android-import arguments once the inputs are complete, the status line or a refusal in the warn note, the imported builds with Remove, the progress bar with its step words and amounts, and the result's files, checks and warnings.
// ROLE: Screens
// TALKS TO: launcher/App/Screens/HomeAndroidImportSection.axaml, launcher/App/Screens/HomeAndroidWording.cs, launcher/App/Screens/ToolsScreen.axaml, launcher/App/Screens/ToolsScreen.axaml.cs, launcher/App/Design/PanelItem.cs, launcher/Core/Actions/AndroidActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/AndroidImportArguments.cs, launcher/Core/Shapes/AndroidDebugBridgeArguments.cs, launcher/Core/Shapes/AndroidSourceKind.cs, launcher/Core/Shapes/AndroidDevice.cs, launcher/Core/Shapes/AndroidDeviceState.cs, launcher/Core/Shapes/AndroidBuildEntry.cs, launcher/Core/Shapes/AndroidImportResult.cs, launcher/Core/Shapes/AndroidBuildFile.cs, launcher/Core/Shapes/AndroidWarning.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Shapes/SdkTool.cs
// EDIT HERE: hosted only by launcher/App/Screens/HomeAndroidSection.axaml.cs (a section hosted by a section, DECISIONS 2026-12-07 fix stage), which runs the import and drives the sheet; the pickers, RememberAdb and the phone list are settable Funcs, so the headless tests never open a dialog or run adb; the sentences are in launcher/App/Screens/HomeAndroidWording.cs.
// WHY LONG: one sheet content with five sources, the phone list and its adb choice, and the progress and result views; the row builders already live in
//           launcher/App/Design/PanelItem.cs, and splitting the rest would add a third section hosted by a section.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using EEH.Core.Actions;
using EEH.Core.Shapes;
using EEH.Launcher.Design;

namespace EEH.Launcher.Screens;

public partial class HomeAndroidImportSection : UserControl
{
    private const string SourceGroup = "android-source";
    private const string PhoneGroup = "android-phone";
    private static readonly AndroidSourceKind[] SourceOrder =
        [AndroidSourceKind.Apk, AndroidSourceKind.Xapk, AndroidSourceKind.Files, AndroidSourceKind.Folder, AndroidSourceKind.Adb];

    private readonly Dictionary<AndroidSourceKind, RadioButton> sourceRows = [];
    private readonly Dictionary<AndroidSourceKind, string> typed = [];
    private readonly ScaleTransform progressScale;
    private AndroidSourceKind source = AndroidSourceKind.Xapk;
    private string? phoneSerial;
    private bool showing;
    private bool listing;
    private int devicesGeneration;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public HomeAndroidImportSection()
    {
        InitializeComponent();
        progressScale = (ScaleTransform)ProgressFill.RenderTransform!;
        AutomationProperties.SetControlTypeOverride(ProgressTrack, AutomationControlType.ProgressBar);
        AutomationProperties.SetIsControlElementOverride(ProgressTrack, true);
        BrowseButton.Content = HomeAndroidWording.BrowseWord;
        RefreshButton.Content = HomeAndroidWording.RefreshWord;
        ChooseAdbButton.Content = HomeAndroidWording.ChooseAdbWord;
        BuildsTitle.Text = HomeAndroidWording.BuildsTitle;
        AutomationProperties.SetName(CheckList, HomeAndroidWording.ChecksName);
        foreach (AndroidSourceKind kind in SourceOrder)
        {
            sourceRows[kind] = AddSourceRow(kind);
        }
        PathBox.TextChanged += (_, _) => OnPathTyped();
        BrowseButton.Click += (_, _) => LastBrowse = BrowseAsync();
        RefreshButton.Click += (_, _) => ListPhones();
        ChooseAdbButton.Click += (_, _) => LastDevices = ChooseAdbAsync();
        SourceList.KeyDown += (_, arguments) => PanelItem.MoveChoice(SourceList, arguments);
        DeviceList.KeyDown += (_, arguments) => PanelItem.MoveChoice(DeviceList, arguments);
        Choose(source);
    }

    // Raised when the arguments may have changed (a source chosen, a path typed or picked, a phone chosen), so the sheet's Import button follows.
    public event EventHandler? InputsChanged;

    // Raised by a build row's Remove; the cluster asks first.
    public event EventHandler<AndroidBuildEntry>? RemoveChosen;

    // The actions; the headless tests replace each one. The phone list and RememberAdb run on a worker thread, the pickers on the UI thread.
    public Func<AndroidDebugBridgeArguments, ActionResult> DevicesAction { get; set; } = AndroidActions.Devices;

    public Func<string, ActionResult> RememberAdbAction { get; set; } = AndroidActions.RememberAdb;

    public Func<TopLevel?, Task<string?>> PickAdbAction { get; set; } = ToolsScreen.PickAdb;

    public Func<TopLevel?, AndroidSourceKind, Task<IReadOnlyList<string>>> PickFilesAction { get; set; } = PickFiles;

    public Func<TopLevel?, Task<string?>> PickFolderAction { get; set; } = PickFolder;

    // The last Browse and phone list started here (the headless tests wait for them).
    public Task LastBrowse { get; private set; } = Task.CompletedTask;

    public Task LastDevices { get; private set; } = Task.CompletedTask;

    public AndroidSourceKind Source => source;

    public RadioButton SourceRow(AndroidSourceKind kind) => sourceRows[kind];

    public TextBox PathField => PathBox;

    public Button Browse => BrowseButton;

    public Button Refresh => RefreshButton;

    public Button ChooseAdb => ChooseAdbButton;

    // The focus when the sources show: the chosen source's row.
    public Control FirstStop => sourceRows[source];

    public string StatusLine => SourceStatus.IsVisible ? SourceStatus.Text ?? string.Empty : StatusNote.IsVisible ? StatusNoteText.Text ?? string.Empty : string.Empty;

    public bool StatusIsWarning => StatusNote.IsVisible;

    public string AdbLine => AdbText.Text ?? string.Empty;

    public string StepLine => StepText.Text ?? string.Empty;

    public string AmountLine => AmountText.Text ?? string.Empty;

    public Control ProgressBar => ProgressTrack;

    public double ProgressShare => progressScale.ScaleX;

    public IReadOnlyList<RadioButton> PhoneRows => DeviceList.Children.OfType<RadioButton>().ToList();

    public IReadOnlyList<Border> BuildRows => BuildList.Children.OfType<Border>().ToList();

    public IReadOnlyList<string> ResultLines => FileList.Children.Concat(CheckList.Children).Concat(WarningList.Children).Select(TextOf).ToList();

    public IReadOnlyList<string> CheckLines => CheckList.Children.Select(TextOf).ToList();

    // The android-import arguments of the chosen source, or null while its input is incomplete (an empty path, no files, no ready phone chosen).
    public AndroidImportArguments? Arguments
    {
        get
        {
            string text = PathBox.Text?.Trim() ?? string.Empty;
            List<string> files = SplitFiles(PathBox.Text);
            return source switch
            {
                AndroidSourceKind.Adb => phoneSerial is null ? null : new AndroidImportArguments(source, Serial: phoneSerial),
                AndroidSourceKind.Files => files.Count == 0 ? null : new AndroidImportArguments(source, Files: files),
                _ => text.Length == 0 ? null : new AndroidImportArguments(source, Path: text),
            };
        }
    }

    // One source row: the source's word and its line, named for UI Automation by the word with the line as help.
    private RadioButton AddSourceRow(AndroidSourceKind kind)
    {
        (string title, string line, _, _) = HomeAndroidWording.SourceWords(kind);
        RadioButton row = PanelItem.Choice(SourceGroup, title, line);
        row.IsCheckedChanged += (_, _) =>
        {
            if (row.IsChecked == true && kind != source)
            {
                Choose(kind);
            }
        };
        SourceList.Children.Add(row);
        return row;
    }

    // Chooses a source: its row checked, its own typed text back in the field (or the phone block), and the phones listed when Phone is chosen.
    public void Choose(AndroidSourceKind kind)
    {
        source = kind;
        sourceRows[kind].IsChecked = true;
        PanelItem.RoveTabStop(SourceList, sourceRows[kind]);
        bool phone = kind == AndroidSourceKind.Adb;
        (_, _, string field, string picker) = HomeAndroidWording.SourceWords(kind);
        PathRow.IsVisible = !phone;
        PhoneRow.IsVisible = phone;
        PathLabel.Text = field;
        AutomationProperties.SetName(PathBox, field);
        AutomationProperties.SetName(BrowseButton, picker);
        showing = true;
        PathBox.Text = typed.GetValueOrDefault(kind, string.Empty);
        showing = false;
        ShowStatus(null);
        if (phone)
        {
            ListPhones();
        }
        InputsChanged?.Invoke(this, EventArgs.Empty);
    }

    // The "Add the OBB file" start: a source with its text already filled in (the stored APKs) and a hint; the caret after the text.
    public void Prefill(AndroidSourceKind kind, string text, string? hint)
    {
        typed[kind] = text;
        Choose(kind);
        PathBox.CaretIndex = text.Length;
        ShowStatus(hint);
    }

    private void OnPathTyped()
    {
        if (!showing)
        {
            typed[source] = PathBox.Text ?? string.Empty;
            InputsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    // "a.apk; b.obb" into its paths (trimmed, empty parts dropped). A path holding a semicolon cannot be given here; Browse or Folder can.
    public static List<string> SplitFiles(string? text) =>
        (text ?? string.Empty).Split(HomeAndroidWording.FilesSeparator.Trim(), StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList();

    // Browse: the system picker for the chosen source. Separate files adds the picked files to the list (so the OBB can join the stored APKs);
    // the others replace the field. A cancelled picker changes nothing.
    private async Task BrowseAsync()
    {
        AndroidSourceKind kind = source;
        TopLevel? top = TopLevel.GetTopLevel(this);
        IReadOnlyList<string> picked = kind == AndroidSourceKind.Folder
            ? (await PickFolderAction(top) is string folder ? [folder] : [])
            : await PickFilesAction(top, kind);
        if (picked.Count == 0 || kind != source)
        {
            return;
        }
        List<string> current = kind == AndroidSourceKind.Files ? SplitFiles(PathBox.Text) : [];
        current.AddRange(picked.Where(path => !current.Contains(path, StringComparer.OrdinalIgnoreCase)));
        PathBox.Text = string.Join(HomeAndroidWording.FilesSeparator, current);
        PathBox.CaretIndex = PathBox.Text.Length;
    }

    // Refresh (and choosing Phone): a press while a list runs is ignored; the button is never turned off, so the focus never leaves the sheet.
    private void ListPhones()
    {
        if (!listing)
        {
            LastDevices = RefreshDevicesAsync();
        }
    }

    // android-devices off the UI thread; only the newest answer is shown. The first ready phone is chosen; a phone that is not ready is shown but cannot be chosen.
    private async Task RefreshDevicesAsync()
    {
        int mine = ++devicesGeneration;
        listing = true;
        phoneSerial = null;
        AdbText.Text = HomeAndroidWording.PhoneFinding;
        DeviceList.Children.Clear();
        DeviceGroup.IsVisible = false;
        var devices = DevicesAction;
        ActionResult result = await Task.Run(() => ActionResult.Guarded(() => devices(new AndroidDebugBridgeArguments()), HomeAndroidWording.StoppedSentence));
        if (mine != devicesGeneration)
        {
            return;
        }
        listing = false;
        ShowDevices(result);
        InputsChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ShowDevices(ActionResult result)
    {
        var adb = result.Ok ? result.Data?.GetValueOrDefault(AndroidActions.AdbKey) as SdkTool : null;
        var phones = (result.Ok ? result.Data?.GetValueOrDefault(AndroidActions.DevicesKey) as IReadOnlyList<AndroidDevice> : null) ?? [];
        string? notReady = HomeAndroidWording.NotReadyLine(phones);
        AdbText.Text = adb is null ? result.Error?.Message ?? HomeAndroidWording.NoResult
            : phones.Count == 0 ? $"{HomeAndroidWording.AdbLine(adb)}. {HomeAndroidWording.NoPhone}"
            : notReady is not null ? $"{HomeAndroidWording.AdbLine(adb)}. {notReady}"
            : HomeAndroidWording.AdbLine(adb);
        ChooseAdbButton.IsVisible = result.Error?.Code == ErrorCode.AdbNotFound;
        foreach (AndroidDevice phone in phones)
        {
            RadioButton row = PanelItem.Choice(PhoneGroup, HomeAndroidWording.PhoneName(phone), HomeAndroidWording.PhoneState(phone));
            row.IsEnabled = phone.State == AndroidDeviceState.Ready;
            row.IsCheckedChanged += (_, _) => ChoosePhone(row, phone.Serial);
            DeviceList.Children.Add(row);
        }
        DeviceGroup.IsVisible = DeviceList.Children.Count > 0;
        if (PhoneRows.FirstOrDefault(row => row.IsEnabled) is { } ready)
        {
            ready.IsChecked = true;
        }
        PanelItem.RoveTabStop(DeviceList);
    }

    private void ChoosePhone(RadioButton row, string serial)
    {
        if (row.IsChecked == true)
        {
            phoneSerial = serial;
            PanelItem.RoveTabStop(DeviceList, row);
            InputsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    // Choose adb.exe (shown when adb was not found): the Tools picker, RememberAdb off the UI thread (it refuses a file that does not answer as adb), then
    // the phones listed again; a refusal stays in the adb line.
    private async Task ChooseAdbAsync()
    {
        string? path = await PickAdbAction(TopLevel.GetTopLevel(this));
        if (path is null || listing)
        {
            return;
        }
        var remember = RememberAdbAction;
        ActionResult remembered = await Task.Run(() => ActionResult.Guarded(() => remember(path), HomeAndroidWording.StoppedSentence));
        if (!remembered.Ok)
        {
            AdbText.Text = remembered.Error?.Message ?? HomeAndroidWording.NoResult;
            return;
        }
        await RefreshDevicesAsync();
    }

    // The status line under the inputs (a hint, the removed build) or, for a refusal, the warn note; both hidden while empty.
    public void ShowStatus(string? line, bool warning = false)
    {
        bool shown = !string.IsNullOrEmpty(line);
        SourceStatus.Text = warning ? string.Empty : line ?? string.Empty;
        SourceStatus.IsVisible = shown && !warning;
        StatusNoteText.Text = warning ? line : string.Empty;
        AutomationProperties.SetName(StatusNote, warning ? line : null);
        StatusNote.IsVisible = shown && warning;
    }

    // The sources view (with its status line or refusal), the progress view, the result view, or nothing (while the sheet asks a question).
    public void ShowSources(string? status, bool warning = false)
    {
        ShowView(SourcesView);
        ShowStatus(status, warning);
    }

    public void ShowNothing() => ShowView(null);

    private void ShowView(Control? view)
    {
        SourcesView.IsVisible = ReferenceEquals(view, SourcesView);
        ProgressView.IsVisible = ReferenceEquals(view, ProgressView);
        ResultView.IsVisible = ReferenceEquals(view, ResultView);
    }

    // The imported builds under the sources, newest first, each with Remove (their icon follows the resource once the sheet shows them).
    public void ShowBuilds(IReadOnlyList<AndroidBuildEntry> builds)
    {
        BuildList.Children.Clear();
        foreach (AndroidBuildEntry entry in builds)
        {
            (string title, string line) = HomeAndroidWording.BuildRow(entry.Build);
            Button remove = PanelItem.Action(HomeAndroidWording.RemoveWord, $"{HomeAndroidWording.RemoveWord} {title}", danger: true);
            remove.Click += (_, _) => RemoveChosen?.Invoke(this, entry);
            BuildList.Children.Add(PanelItem.Build(PanelItem.Icon(this, "IconPhone", null), title, line, remove));
        }
        BuildsBlock.IsVisible = builds.Count > 0;
    }

    // The progress view at zero, then each progress line: the bar (KiB done of total, named by its amounts), the step words only when the step changes
    // (a screen reader hears each step once), and the amounts in a line that is not live.
    public void StartProgress()
    {
        StepText.Text = string.Empty;
        ShowProgress(new ProgressLine(AndroidActions.ReadingStep, 0, 1));
        ShowView(ProgressView);
    }

    public void ShowProgress(ProgressLine line)
    {
        progressScale.ScaleX = line.Total <= 0 ? 0 : Math.Clamp((double)line.Done / line.Total, 0, 1);
        string words = HomeAndroidWording.StepWords(line.Step);
        if (StepText.Text != words)
        {
            StepText.Text = words;
        }
        AmountText.Text = HomeAndroidWording.AmountLine(line);
        AmountText.IsVisible = AmountText.Text.Length > 0;
        AutomationProperties.SetName(ProgressTrack, AmountText.Text.Length > 0 ? $"{words}: {AmountText.Text}" : words);
    }

    // The result: one row per stored file with its size, the checks it passed, then one warning note per warning, in the core's own words.
    public void ShowResult(AndroidImportResult result)
    {
        FileList.Children.Clear();
        CheckList.Children.Clear();
        WarningList.Children.Clear();
        foreach (AndroidBuildFile file in result.Build.Files)
        {
            FileList.Children.Add(PanelItem.Build(PanelItem.Icon(this, "IconDocument", "ok"), file.Name, HomeAndroidWording.Size(file.Size), null));
        }
        foreach (string check in HomeAndroidWording.Checks(result.Build))
        {
            Border row = PanelItem.Build(PanelItem.Icon(this, "IconCheck", "ok"), check, string.Empty, null);
            AutomationProperties.SetName(row, check);
            CheckList.Children.Add(row);
        }
        foreach (AndroidWarning warning in result.Build.Warnings)
        {
            WarningList.Children.Add(PanelItem.WarningNote(this, warning.Message));
        }
        ShowView(ResultView);
    }

    // A result row's or warning's words, for the headless tests.
    private static string TextOf(Control control) =>
        string.Join(" ", control.GetLogicalDescendants().OfType<TextBlock>().Select(text => text.Text).Where(text => !string.IsNullOrEmpty(text)));

    // The system file picker (Separate files takes several); the local paths only (TryGetLocalPath), never a stream: the action reads the files.
    private static async Task<IReadOnlyList<string>> PickFiles(TopLevel? top, AndroidSourceKind kind)
    {
        if (top?.StorageProvider is not { CanOpen: true } storage)
        {
            return [];
        }
        string[] patterns = kind switch { AndroidSourceKind.Apk => ["*.apk"], AndroidSourceKind.Xapk => ["*.xapk"], _ => ["*.apk", "*.obb"] };
        var options = new FilePickerOpenOptions
        {
            Title = HomeAndroidWording.SourceWords(kind).Picker, AllowMultiple = kind == AndroidSourceKind.Files,
            FileTypeFilter = [new FilePickerFileType(HomeAndroidWording.SourceWords(kind).Title) { Patterns = patterns }],
        };
        IReadOnlyList<IStorageFile> files = await storage.OpenFilePickerAsync(options);
        return files.Select(file => file.TryGetLocalPath()).OfType<string>().ToList();
    }

    private static async Task<string?> PickFolder(TopLevel? top)
    {
        if (top?.StorageProvider is not { CanPickFolder: true } storage)
        {
            return null;
        }
        var options = new FolderPickerOpenOptions { Title = HomeAndroidWording.SourceWords(AndroidSourceKind.Folder).Picker, AllowMultiple = false };
        IReadOnlyList<IStorageFolder> folders = await storage.OpenFolderPickerAsync(options);
        return folders.Count == 0 ? null : folders[0].TryGetLocalPath();
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: launcher/App/Screens/HomeAndroidSection.axaml.cs creates this section and shows it in the stage's sheet)
}
