// FILE: launcher/App/Screens/GameplayReshadeSection.axaml.cs
// WHAT: The ReShade row's behaviour on the Gameplay and graphics screen (2026-12-13, the optional ReShade add-on): reads reshade-status for the install (nothing contacted) and shows one row: not installed offers "Install ReShade (optional)"; the launcher's own install shows its version with "Update to x.y.z" when one is available (else Check for update) and Remove; a ReShade the user installed shows "installed by you" and only "Let the launcher manage ReShade". Install, update and manage first read the preview (nothing contacted), then ask on the stage's sheet with the sources, the approximate size, "not affiliated" and "no checksums"; the download runs off the UI thread with its progress on the screen's status line and Stop; a success raises a toast and Changed. Once, when the app's desktop start allows it, the daily update check runs for the launcher's own install.
// ROLE: Screens
// TALKS TO: launcher/App/Screens/GameplayReshadeSection.axaml, launcher/App/Screens/GameplayReshadeWording.cs, launcher/App/Design/PanelItem.cs, launcher/Core/Actions/ReshadeActions.cs, launcher/Core/Actions/ReshadeInstallActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Shapes/ReshadeArguments.cs, launcher/Core/Shapes/ReshadeOwner.cs, launcher/Core/Shapes/ReshadePreview.cs, launcher/Core/Shapes/ReshadeStatus.cs, launcher/Core/Shapes/Install.cs, launcher/Core/Shapes/ReshadeState.cs
// EDIT HERE: every action is a settable Func so the headless tests never download; the sentences are in launcher/App/Screens/GameplayReshadeWording.cs.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using EEH.Core.Actions;
using EEH.Core.Shapes;
using EEH.Launcher.Design;

namespace EEH.Launcher.Screens;

public partial class GameplayReshadeSection : UserControl
{
    private ReshadeStatus? status;
    private string? installFolder;
    private bool running;
    private bool startChecked;
    private int loadGeneration;
    private CancellationTokenSource? stopping;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public GameplayReshadeSection()
    {
        InitializeComponent();
        Show(null);
    }

    // After a write that changed the game folder: "install", "update", "adopt" or "remove" (the screen stores the wish and reads the options again).
    public event EventHandler<string>? Changed;

    // The actions; the headless tests replace each one. They run on a worker thread.
    public Func<string, ActionResult> StatusAction { get; set; } = folder => ReshadeActions.Status(new ReshadeArguments(folder));

    public Func<string, ActionResult> CheckAction { get; set; } = folder => ReshadeActions.Status(new ReshadeArguments(folder, Check: true));

    // install, update or adopt (the operation word), with the arguments, the progress and Stop's token.
    public Func<string, ReshadeArguments, IProgress<ProgressLine>?, CancellationToken, ActionResult> OperationAction { get; set; } = Operate;

    public Func<ReshadeArguments, ActionResult> RemoveAction { get; set; } = arguments => ReshadeActions.Remove(arguments);

    // The daily check at start (null: nothing contacted); only the app's desktop start sets CheckAtStartEnabled.
    public Func<string, ActionResult?> CheckAtStartAction { get; set; } = folder => ReshadeActions.CheckAtStart(folder, DateTimeOffset.UtcNow);

    public bool CheckAtStartEnabled { get; set; }

    // The stage's sheet and toast, and the screen's status line.
    public Func<string, string, string, bool, Task<bool>> ConfirmAction { get; set; } = (_, _, _, _) => Task.FromResult(false);

    public Action<string> ToastAction { get; set; } = _ => { };

    public Action<string> AnnounceAction { get; set; } = _ => { };

    public Task Loading { get; private set; } = Task.CompletedTask;

    public Task LastOperation { get; private set; } = Task.CompletedTask;

    public ReshadeStatus? Status => status;

    public StackPanel Rows => ReshadeRows;

    // The buttons of the row now (the headless tests press them).
    public IReadOnlyList<Button> Buttons => ReshadeRows.GetLogicalDescendants().OfType<Button>().ToList();

    // The install the screen shows; a new folder reads the status again.
    public string? InstallFolder
    {
        get => installFolder;
        set
        {
            if (value != installFolder)
            {
                installFolder = value;
                Loading = LoadAsync();
            }
        }
    }

    public Task RefreshAsync() => Loading = LoadAsync();

    private static ActionResult Operate(string operation, ReshadeArguments arguments, IProgress<ProgressLine>? progress, CancellationToken cancellation) => operation switch
    {
        ReshadeInstallActions.UpdateOperation => ReshadeInstallActions.Update(arguments, progress, cancellation),
        ReshadeInstallActions.AdoptOperation => ReshadeInstallActions.Adopt(arguments, progress, cancellation),
        _ => ReshadeInstallActions.Install(arguments, progress, cancellation),
    };

    // The status read (and, the first time the app's start allows it, the daily check); only the newest read is shown.
    private async Task LoadAsync()
    {
        int mine = ++loadGeneration;
        string? folder = installFolder;
        (var read, var check) = (StatusAction, CheckAtStartAction);
        bool checkNow = folder is not null && CheckAtStartEnabled && !startChecked;
        startChecked |= checkNow;
        ActionResult? result = folder is null ? null : await Task.Run(() => ActionResult.Guarded(() => read(folder), problem => problem));
        ActionResult? checkedResult = checkNow ? await Task.Run(() => Quietly(() => check(folder!))) : null;
        if (mine == loadGeneration)
        {
            Show(StatusOf(checkedResult) ?? StatusOf(result));
        }
    }

    // The start check never shows a refusal (it was not asked for); it only refreshes the row when it read something.
    private static ActionResult? Quietly(Func<ActionResult?> work)
    {
        try
        {
            return work();
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static ReshadeStatus? StatusOf(ActionResult? result) => result?.Ok == true ? result.Data?.GetValueOrDefault(ReshadeActions.ReshadeKey) as ReshadeStatus : null;

    // One row: the icon, the title and line for the owner, and the buttons that owner may use (Stop alone while a download runs).
    private void Show(ReshadeStatus? shown)
    {
        status = shown;
        ReshadeRows.Children.Clear();
        string tone = shown is null || shown.Owner == ReshadeOwner.None ? "accent" : shown.Interrupted || shown.State == ReshadeState.Conflict ? "warn" : "ok";
        Control lead = PanelItem.Icon(this, "IconSliders", tone == "accent" ? null : tone);
        ReshadeRows.Children.Add(PanelItem.Build(lead, GameplayReshadeWording.TitleOf(shown), GameplayReshadeWording.LineOf(shown), ButtonsOf(shown)));
        SetEnabled();
    }

    private Control? ButtonsOf(ReshadeStatus? shown)
    {
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        if (stopping is not null)
        {
            buttons.Children.Add(Action(GameplayReshadeWording.StopLabel, GameplayReshadeWording.StopName, false, () => stopping?.Cancel()));
            return buttons;
        }
        if (shown is null || (shown.State == ReshadeState.Conflict && !shown.Interrupted))
        {
            return null;
        }
        buttons.Children.AddRange(shown.Owner switch
        {
            ReshadeOwner.Launcher => [shown.UpdateAvailable
                ? Action(GameplayReshadeWording.UpdateLabel(shown), GameplayReshadeWording.UpdateName, false, () => LastOperation = OperateAsync(ReshadeInstallActions.UpdateOperation))
                : Action(GameplayReshadeWording.CheckLabel, GameplayReshadeWording.CheckName, false, () => LastOperation = CheckAsync()),
                Action(GameplayReshadeWording.RemoveLabel, GameplayReshadeWording.RemoveName, true, () => LastOperation = RemoveAsync())],
            ReshadeOwner.User => [Action(GameplayReshadeWording.ManageLabel, GameplayReshadeWording.ManageLabel, false, () => LastOperation = OperateAsync(ReshadeInstallActions.AdoptOperation))],
            _ => [Action(GameplayReshadeWording.InstallLabel, GameplayReshadeWording.InstallName, false, () => LastOperation = OperateAsync(ReshadeInstallActions.InstallOperation))],
        });
        return buttons;
    }

    private static Button Action(string label, string name, bool danger, Action pressed)
    {
        Button button = PanelItem.Action(label, name, danger);
        button.Click += (_, _) => pressed();
        return button;
    }

    // Install, update or manage: the preview (nothing contacted, refusals shown at once), the sheet, then the download with progress and Stop.
    public async Task OperateAsync(string operation)
    {
        string? folder = installFolder;
        if (running || folder is null)
        {
            return;
        }
        Begin();
        var operate = OperationAction;
        ActionResult preview = await Task.Run(() => ActionResult.Guarded(() => operate(operation, new ReshadeArguments(folder), null, CancellationToken.None), problem => problem));
        bool yes = preview.Ok && preview.Data?.GetValueOrDefault(ReshadeInstallActions.PreviewKey) is ReshadePreview shown
            && await ConfirmAction(GameplayReshadeWording.SheetTitleOf(operation), GameplayReshadeWording.SheetBodyOf(shown, operation == ReshadeInstallActions.AdoptOperation),
                GameplayReshadeWording.ConfirmWordOf(operation), false);
        if (!yes)
        {
            await FinishAsync(operation, preview.Ok ? null : preview);
            return;
        }
        ActionResult result = await DownloadAsync(operate, operation, folder);
        await FinishAsync(operation, result);
    }

    // The confirmed operation off the UI thread; its progress lines go to the status line until it returns (a late line is dropped).
    private async Task<ActionResult> DownloadAsync(Func<string, ReshadeArguments, IProgress<ProgressLine>?, CancellationToken, ActionResult> operate, string operation, string folder)
    {
        using var stop = new CancellationTokenSource();
        stopping = stop;
        Show(status);
        bool live = true;
        var progress = new Progress<ProgressLine>(line =>
        {
            if (live)
            {
                AnnounceAction(GameplayReshadeWording.ProgressOf(line));
            }
        });
        AnnounceAction(GameplayReshadeWording.CheckingLine);
        ActionResult result = await Task.Run(() => ActionResult.Guarded(() => operate(operation, new ReshadeArguments(folder, Confirm: true), progress, stop.Token), problem => problem));
        live = false;
        stopping = null;
        return result;
    }

    // Remove after the sheet (destructive), off the UI thread.
    public async Task RemoveAsync()
    {
        string? folder = installFolder;
        if (running || folder is null)
        {
            return;
        }
        Begin();
        if (!await ConfirmAction(GameplayReshadeWording.RemoveSheetTitle, GameplayReshadeWording.RemoveBody, GameplayReshadeWording.RemoveLabel, true))
        {
            await FinishAsync("remove", null);
            return;
        }
        AnnounceAction(GameplayReshadeWording.RemovingLine);
        var remove = RemoveAction;
        ActionResult result = await Task.Run(() => ActionResult.Guarded(() => remove(new ReshadeArguments(folder)), problem => problem));
        await FinishAsync("remove", result);
    }

    // Check for update now (the user asked): the newest release read, then the row; "already the newest" when nothing is newer.
    public async Task CheckAsync()
    {
        string? folder = installFolder;
        if (running || folder is null)
        {
            return;
        }
        Begin();
        AnnounceAction(GameplayReshadeWording.CheckingLine);
        var check = CheckAction;
        ActionResult result = await Task.Run(() => ActionResult.Guarded(() => check(folder), problem => problem));
        running = false;
        ReshadeStatus? read = StatusOf(result);
        Show(read ?? status);
        AnnounceAction(!result.Ok ? result.Error?.Message ?? GameplayReshadeWording.NoResult : read is { UpdateAvailable: true } ? GameplayReshadeWording.LineOf(read) : GameplayReshadeWording.UpToDateLine);
    }

    private void Begin()
    {
        running = true;
        SetEnabled();
        AnnounceAction(string.Empty);
    }

    // The end of an operation: its sentence (a refusal, the files left, "already the newest"), the toast and Changed after a write, the row read again.
    private async Task FinishAsync(string operation, ActionResult? result)
    {
        running = false;
        bool upToDate = result?.Data?.GetValueOrDefault(ReshadeInstallActions.UpToDateKey) is true;
        bool wrote = result?.Ok == true && !upToDate && result.Data?.GetValueOrDefault(ReshadeInstallActions.ConfirmedKey) is not false;
        string line = result is null ? string.Empty : upToDate ? GameplayReshadeWording.UpToDateLine
            : GameplayReshadeWording.OutcomeOf(result, result.Data?.GetValueOrDefault(ReshadeActions.KeptKey) as IReadOnlyList<string>);
        AnnounceAction(line);
        if (wrote)
        {
            ToastAction(GameplayReshadeWording.ToastOf(operation));
            Changed?.Invoke(this, operation);
        }
        await LoadAsync();
    }

    private void SetEnabled()
    {
        foreach (Button button in Buttons)
        {
            button.IsEnabled = !running || stopping is not null;
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: launcher/App/Screens/GameplayScreen.axaml.cs hosts this row in its Graphics group and hands it the stage's sheet, toast and status line)
}
