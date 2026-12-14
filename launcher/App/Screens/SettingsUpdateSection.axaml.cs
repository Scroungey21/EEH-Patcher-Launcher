// FILE: launcher/App/Screens/SettingsUpdateSection.axaml.cs
// WHAT: The launcher's own update group in Settings (2026-12-13): the switches "Check for launcher updates" and (fix stage) "Install launcher updates automatically" (each on unless the user turned it off; the second downloads and stages a newer release at the start check, installed when the launcher closes), the status row (this version; "Launcher <version> is available" with Download and restart, or Open release page when this launcher was not installed from a release ZIP or its folder cannot be written; Go back to <version> once after an update; Check now), the daily check once at the app's start, and Download and restart: the sheet, the download off the UI thread with its progress and Stop, then the updater started and the app closed (the updater swaps the files and starts the launcher again). StatusChanged tells Home when a newer release is known.
// ROLE: Screens
// TALKS TO: launcher/App/Screens/SettingsUpdateSection.axaml, launcher/App/Screens/SettingsUpdateWording.cs, launcher/App/Design/PanelItem.cs, launcher/App/Design/SwitchControl.cs, launcher/Core/Actions/LauncherUpdateActions.cs, launcher/Core/Actions/LauncherDownloadActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/LauncherUpdateArguments.cs, launcher/Core/Shapes/LauncherUpdateStatus.cs, launcher/Core/Shapes/ProgressLine.cs
// EDIT HERE: every action is a settable Func so the headless tests never contact anything or close the app; the sentences are SettingsUpdateWording.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using EEH.Core.Actions;
using EEH.Core.Shapes;
using EEH.Launcher.Design;

namespace EEH.Launcher.Screens;

public partial class SettingsUpdateSection : UserControl
{
    private LauncherUpdateStatus? status;
    private bool running;
    private bool showing;
    private bool startChecked;
    private int loadGeneration;
    private CancellationTokenSource? stopping;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public SettingsUpdateSection()
    {
        InitializeComponent();
        UpdateCheckSwitch.IsCheckedChanged += (_, _) => SwitchChanged(UpdateCheckSwitch, SetCheckAction, SettingsUpdateWording.SwitchOnLine, SettingsUpdateWording.SwitchOffLine);
        AutoInstallSwitch.IsCheckedChanged += (_, _) => SwitchChanged(AutoInstallSwitch, SetAutoAction, SettingsUpdateWording.AutoOnLine, SettingsUpdateWording.AutoOffLine);
        Show(null);
    }

    // The status after every read: Home shows "Launcher <version> is available" from it.
    public event EventHandler<LauncherUpdateStatus?>? StatusChanged;

    // The actions; the headless tests replace each one. They run on a worker thread.
    public Func<ActionResult> StatusAction { get; set; } = () => LauncherUpdateActions.Status(new LauncherUpdateArguments());

    public Func<IProgress<ProgressLine>?, CancellationToken, ActionResult> CheckAction { get; set; } = (progress, stop) => LauncherUpdateActions.Check(new LauncherUpdateArguments(), progress, stop);

    public Func<IProgress<ProgressLine>?, CancellationToken, ActionResult> DownloadAction { get; set; } = (progress, stop) => LauncherDownloadActions.Download(new LauncherUpdateArguments(Confirm: true), progress, stop);

    // The updater started for a staged or kept release folder (it waits for this app to close, then swaps and restarts it).
    public Func<string, ActionResult> StartApplyAction { get; set; } = staged => LauncherUpdateActions.StartApply(null, staged, LauncherUpdateActions.OwnProcessId, restart: true);

    public Func<ActionResult> GoBackAction { get; set; } = () => LauncherUpdateActions.GoBack(new LauncherUpdateArguments(Confirm: true, Restart: true), LauncherUpdateActions.OwnProcessId);

    public Func<bool> OpenPageAction { get; set; } = LauncherUpdateActions.OpenReleasePage;

    public Func<bool> ReadCheckAction { get; set; } = LauncherUpdateActions.UpdateCheckOn;

    public Func<bool, ActionResult> SetCheckAction { get; set; } = LauncherUpdateActions.SetUpdateCheck;

    public Func<bool> ReadAutoAction { get; set; } = LauncherUpdateActions.AutoInstallOn;

    public Func<bool, ActionResult> SetAutoAction { get; set; } = LauncherUpdateActions.SetAutoInstall;

    // The daily check at start (null: nothing contacted); only the app's desktop start sets CheckAtStartEnabled.
    public Func<LauncherUpdateStatus?> CheckAtStartAction { get; set; } = () => LauncherUpdateActions.CheckAtStart(DateTimeOffset.UtcNow);

    public bool CheckAtStartEnabled { get; set; }

    // The stage's sheet, and what closes the app after the updater started (the app sets it; the tests record it).
    public Func<string, string, string, bool, Task<bool>> ConfirmAction { get; set; } = (_, _, _, _) => Task.FromResult(false);

    public Action CloseAction { get; set; } = () => { };

    public Task Loading { get; private set; } = Task.CompletedTask;

    public Task LastOperation { get; private set; } = Task.CompletedTask;

    public LauncherUpdateStatus? Status => status;

    public SwitchControl CheckSwitch => UpdateCheckSwitch;

    public SwitchControl AutoSwitch => AutoInstallSwitch;

    public string StatusLine => UpdateStatus.Text ?? string.Empty;

    public IReadOnlyList<Button> Buttons => UpdateRows.GetLogicalDescendants().OfType<Button>().ToList();

    // The switch and the status read (and, the first time the app's start allows it, the daily check); only the newest read is shown.
    public Task RefreshAsync() => Loading = LoadAsync();

    private async Task LoadAsync()
    {
        int mine = ++loadGeneration;
        (var read, var readCheck, var readAuto, var check) = (StatusAction, ReadCheckAction, ReadAutoAction, CheckAtStartAction);
        bool checkNow = CheckAtStartEnabled && !startChecked;
        startChecked |= checkNow;
        bool on = await Task.Run(() => Quietly(() => readCheck(), true));
        bool auto = await Task.Run(() => Quietly(() => readAuto(), true));
        ActionResult result = await Task.Run(() => ActionResult.Guarded(read, problem => problem));
        LauncherUpdateStatus? checkedStatus = checkNow ? await Task.Run(() => Quietly(check, null)) : null;
        if (mine == loadGeneration)
        {
            showing = true;
            UpdateCheckSwitch.IsChecked = on;
            AutoInstallSwitch.IsChecked = auto;
            showing = false;
            Show(checkedStatus ?? StatusOf(result));
        }
    }

    // The start check never shows a refusal (it was not asked for).
    private static T Quietly<T>(Func<T> work, T fallback)
    {
        try
        {
            return work();
        }
        catch (Exception)
        {
            return fallback;
        }
    }

    private static LauncherUpdateStatus? StatusOf(ActionResult? result) => result?.Ok == true ? result.Data?.GetValueOrDefault(LauncherUpdateActions.UpdateKey) as LauncherUpdateStatus : null;

    // One row: the title and line for the status, and its buttons (Stop alone while a download runs).
    private void Show(LauncherUpdateStatus? shown)
    {
        status = shown;
        UpdateRows.Children.Clear();
        string? tone = shown is null ? null : shown.Interrupted ? "warn" : shown.UpdateAvailable ? null : "ok";
        Control lead = PanelItem.Icon(this, "IconRestore", tone);
        UpdateRows.Children.Add(PanelItem.Build(lead, SettingsUpdateWording.TitleOf(shown), SettingsUpdateWording.LineOf(shown), ButtonsOf(shown)));
        foreach (Button button in Buttons)
        {
            button.IsEnabled = !running || stopping is not null;
        }
        StatusChanged?.Invoke(this, shown);
    }

    private StackPanel ButtonsOf(LauncherUpdateStatus? shown)
    {
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        if (stopping is not null)
        {
            buttons.Children.Add(Action(SettingsUpdateWording.StopLabel, SettingsUpdateWording.StopName, () => stopping?.Cancel()));
            return buttons;
        }
        if (shown is { UpdateAvailable: true })
        {
            buttons.Children.Add(shown.Managed ? Action(SettingsUpdateWording.DownloadLabel, SettingsUpdateWording.DownloadLabel, () => LastOperation = DownloadAsync())
                : Action(SettingsUpdateWording.PageLabel, SettingsUpdateWording.PageName, () => OpenPageAction()));
        }
        if (shown?.GoBackVersion is { } older)
        {
            buttons.Children.Add(Action(SettingsUpdateWording.BackLabelOf(older), SettingsUpdateWording.BackLabelOf(older), () => LastOperation = GoBackAsync(older)));
        }
        buttons.Children.Add(Action(SettingsUpdateWording.CheckLabel, SettingsUpdateWording.CheckName, () => LastOperation = CheckAsync()));
        return buttons;
    }

    private static Button Action(string label, string name, Action pressed)
    {
        Button button = PanelItem.Action(label, name, false);
        button.Click += (_, _) => pressed();
        return button;
    }

    // Check now: one read of the release list, then the row; "the newest release" when nothing is newer.
    public async Task CheckAsync()
    {
        if (running)
        {
            return;
        }
        Begin(SettingsUpdateWording.CheckingLine);
        var check = CheckAction;
        ActionResult result = await Task.Run(() => ActionResult.Guarded(() => check(null, CancellationToken.None), problem => problem));
        running = false;
        LauncherUpdateStatus? read = StatusOf(result);
        Show(read ?? status);
        Announce(!result.Ok ? result.Error?.Message ?? SettingsUpdateWording.NoResult
            : read is { UpdateAvailable: true } ? SettingsUpdateWording.LineOf(read) : read?.Latest is null ? SettingsUpdateWording.NoReleaseLine : SettingsUpdateWording.UpToDateLine);
    }

    // Download and restart: the sheet, the download with progress and Stop, then the updater started and the app closed. A folder that cannot be
    // updated in place opens the release page instead.
    public async Task DownloadAsync()
    {
        LauncherUpdateStatus? shown = status;
        if (running || shown?.Latest is null || !await ConfirmAction(SettingsUpdateWording.SheetTitle, SettingsUpdateWording.SheetBodyOf(shown), SettingsUpdateWording.DownloadLabel, false))
        {
            return;
        }
        Begin(SettingsUpdateWording.CheckingLine);
        using var stop = new CancellationTokenSource();
        stopping = stop;
        Show(status);
        bool live = true;
        var progress = new Progress<ProgressLine>(line =>
        {
            if (live)
            {
                Announce(SettingsUpdateWording.ProgressOf(line, shown.Latest.Version));
            }
        });
        var download = DownloadAction;
        ActionResult result = await Task.Run(() => ActionResult.Guarded(() => download(progress, stop.Token), problem => problem));
        (live, stopping) = (false, null);
        await FinishAsync(result, result.Data?.GetValueOrDefault(LauncherDownloadActions.StagedKey) as string);
    }

    // Go back to the kept older version, after the sheet.
    public async Task GoBackAsync(string older)
    {
        if (running || !await ConfirmAction(SettingsUpdateWording.BackSheetTitle, SettingsUpdateWording.BackSheetBodyOf(older), SettingsUpdateWording.BackLabelOf(older), false))
        {
            return;
        }
        Begin(SettingsUpdateWording.RestartingLine);
        var goBack = GoBackAction;
        ActionResult result = await Task.Run(() => ActionResult.Guarded(goBack, problem => problem));
        await FinishAsync(result, null);
    }

    // The end: a staged release starts the updater; an updater that started closes the app; otherwise the sentence (and the release page when
    // this folder cannot be updated in place), and the row read again.
    private async Task FinishAsync(ActionResult result, string? staged)
    {
        if (result.Ok && staged is not null)
        {
            var start = StartApplyAction;
            result = await Task.Run(() => ActionResult.Guarded(() => start(staged), problem => problem));
        }
        running = false;
        bool started = result.Ok && result.Data?.ContainsKey(LauncherUpdateActions.StartedKey) == true;
        if (result.Error?.Code is ErrorCode.UpdateFolderNotWritable or ErrorCode.UpdateNotManaged)
        {
            OpenPageAction();
        }
        Announce(started ? SettingsUpdateWording.RestartingLine : result.Ok ? SettingsUpdateWording.UpToDateLine : result.Error?.Message ?? SettingsUpdateWording.NoResult);
        if (started)
        {
            CloseAction();
            return;
        }
        await LoadAsync();
    }

    private void Begin(string line)
    {
        running = true;
        Show(status);
        Announce(line);
    }

    private void SwitchChanged(SwitchControl changed, Func<bool, ActionResult> write, string onLine, string offLine)
    {
        if (!showing)
        {
            bool on = changed.IsChecked == true;
            LastOperation = WriteAsync(changed, write, on, on ? onLine : offLine);
        }
    }

    // One switch written off the UI thread; a failure puts it back.
    private async Task WriteAsync(SwitchControl changed, Func<bool, ActionResult> write, bool on, string line)
    {
        changed.IsEnabled = false;
        ActionResult result = await Task.Run(() => ActionResult.Guarded(() => write(on), problem => problem));
        changed.IsEnabled = true;
        if (!result.Ok)
        {
            showing = true;
            changed.IsChecked = !on;
            showing = false;
        }
        Announce(result.Ok ? line : result.Error?.Message ?? SettingsUpdateWording.NoResult);
    }

    // A polite live region, hidden while empty.
    private void Announce(string sentence)
    {
        UpdateStatus.IsVisible = sentence.Length > 0;
        UpdateStatus.Text = sentence;
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: launcher/App/Screens/SettingsScreen.axaml hosts this group; launcher/App/MainWindowWiring.cs hands it the sheet and Home's button)
}
