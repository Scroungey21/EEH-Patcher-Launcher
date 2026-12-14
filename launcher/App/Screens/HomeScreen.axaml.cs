// FILE: launcher/App/Screens/HomeScreen.axaml.cs
// WHAT: Home's behaviour (BUILD_PROMPT 5.1): fits the title, shows the Play sprite or its fallback, switches between the Windows and Android clusters, shows the status sentence and the three chips; runs Play off the UI thread on the install the stage found (the step words and then the live timer in the session card, Force quit only after the sheet), shows the one-line summary or the refusal (with one Repair button for PATCH_NOT_READY; Phase 6: the mods count in the summary and Open Mods for a refusal about mods, H2), and hosts the Android cluster. A pending crash recovery takes over the sentence, after the last session's summary when that session kept its record.
// ROLE: Screens
// TALKS TO: launcher/App/Screens/HomeScreen.axaml, launcher/App/Screens/HomeSessionSection.axaml, launcher/App/Screens/HomeSessionSection.axaml.cs, launcher/App/Screens/HomeSessionWording.cs, launcher/App/Screens/HomeAndroidSection.axaml, launcher/App/Screens/HomeAndroidSection.axaml.cs, launcher/App/Screens/GameFilesScreen.axaml, launcher/App/Screens/GameFilesScreen.axaml.cs, launcher/App/Screens/GameFilesPatchWording.cs, launcher/App/Design/DataFolderFonts.cs, launcher/App/Design/IconGlyph.cs, launcher/Core/Actions/InstallActions.cs, launcher/Core/Actions/PatchActions.cs, launcher/Core/Actions/PlayActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/Install.cs, launcher/Core/Shapes/PatchOperation.cs, launcher/Core/Shapes/PatchState.cs, launcher/Core/Shapes/PatchStatus.cs, launcher/Core/Shapes/PlayArguments.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Shapes/RepairArguments.cs, launcher/Core/Shapes/SessionLine.cs, launcher/Core/Shapes/SessionState.cs, launcher/Core/Shapes/SessionSummary.cs
// EDIT HERE: the status sentences are the constants in SETUP and StatusSentence; the Play cluster's words are in launcher/App/Screens/HomeSessionWording.cs; every action is a settable Func so the headless tests never start a game.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using EEH.Core.Actions;
using EEH.Core.Shapes;
using EEH.Launcher.Design;

namespace EEH.Launcher.Screens;

public partial class HomeScreen : UserControl
{
    public const string CheckingLine = "Checking the game files.";
    public const string NotFoundLine = "The game was not found. Open Game files to choose its folder.";
    public const string RecoveryLine = "The last session did not end normally. Open Saves to keep the current save or restore the backup.";
    private const string ChipName = "Offline patch";
    private const string ProfileName = "Profile";
    private const string ModeName = "Mode";
    private const string OkClass = "ok";
    private const string WarnClass = "warn";
    private const double TitleViewportShare = 0.054;
    private const double TitleMinimum = 40;
    private const double TitleMaximum = 73.6;
    private const double TitleLineHeight = 0.92;

    private string windowsLine = CheckingLine;
    private string? sessionSentence;
    private string? installFolder;
    private CancellationTokenSource? forceQuit;
    private bool android;
    private bool hasPatch;
    private bool hasProfile;
    private bool recoveryPending;
    private bool gameStillRunning;
    private bool sessionKept;
    private bool playing;
    private bool repairing;
    private bool askingForceQuit;
    private bool keyboardPress;
    private NavigationMethod startedWith = NavigationMethod.Unspecified;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public HomeScreen()
    {
        InitializeComponent();
        PlayButton.AddHandler(KeyDownEvent, (_, key) => keyboardPress = key.Key is Key.Enter or Key.Space, RoutingStrategies.Tunnel);
        PlayButton.AddHandler(PointerPressedEvent, (_, _) => keyboardPress = false, RoutingStrategies.Tunnel);
        PlayButton.Click += (_, _) => PlayAsync(keyboardPress ? NavigationMethod.Tab : NavigationMethod.Unspecified);
        RepairButton.Click += (_, _) => RepairAsync();
        OpenModsButton.Click += (_, _) => ModsChosen?.Invoke(this, EventArgs.Empty);
        Session.ForceQuitChosen += (_, _) => LastForceQuit = AskForceQuitAsync();
        LaunchOptionsButton.Click += (_, _) => LaunchOptionsChosen?.Invoke(this, EventArgs.Empty);
        PatchChip.Click += (_, _) => PatchChipChosen?.Invoke(this, EventArgs.Empty);
        ProfileChip.Click += (_, _) => ProfileChipChosen?.Invoke(this, EventArgs.Empty);
        ModeChip.Click += (_, _) => LaunchOptionsChosen?.Invoke(this, EventArgs.Empty);
        ShowCluster();
    }

    // The round launch-options button and the mode chip: both open Gameplay and graphics.
    public event EventHandler? LaunchOptionsChosen;

    public event EventHandler? PatchChipChosen;

    public event EventHandler? ProfileChipChosen;

    // Phase 6: Open Mods after a refusal whose way out is in Mods (H2), and a Play that started (Mods holds its writes until SessionEnded).
    public event EventHandler? ModsChosen;

    public event EventHandler? SessionStarted;

    public Button OpenMods => OpenModsButton;

    // 2026-12-13: "Launcher <version> is available"; launcher/App/MainWindowWiring.cs sets its words, shows it and opens Settings with it.
    public Button LauncherUpdate => LauncherUpdateButton;

    // Raised when a Play click ends (a refusal or a finished session): the stage reads the saves again and brings the window forward.
    public event EventHandler<ActionResult>? SessionEnded;

    // Raised after Home's Repair button ran (the install folder): the stage reads the patch state again.
    public event EventHandler<string>? PatchRepaired;

    // The actions; the headless tests replace each one. They run on a worker thread (the picker on the UI thread).
    public Func<PlayArguments, IProgress<ProgressLine>, IProgress<SessionLine>, CancellationToken, ActionResult> PlayAction { get; set; } =
        (arguments, progress, session, token) => PlayActions.Play(arguments, progress, session, token);

    public Func<string, IProgress<ProgressLine>, ActionResult> RepairAction { get; set; } = (folder, progress) => PatchActions.Repair(new RepairArguments(folder), progress);

    // The stage's sheet (title, body, confirm word, destructive) and its Dismiss; until the stage sets them nothing is ever confirmed.
    public Func<string, string, string, bool, Task<bool>> ConfirmAction { get; set; } = (_, _, _, _) => Task.FromResult(false);

    public Action DismissAction { get; set; } = () => { };

    public Action<string> ToastAction { get; set; } = _ => { };

    public HomeSessionSection SessionCard => Session;

    public HomeAndroidSection AndroidSection => Android;

    // The last Play, Force quit question and Repair started here (the headless tests wait for them).
    public Task LastPlay { get; private set; } = Task.CompletedTask;

    public Task LastForceQuit { get; private set; } = Task.CompletedTask;

    public Task LastRepair { get; private set; } = Task.CompletedTask;

    public bool IsPlaying => playing;

    public string? InstallFolder => installFolder;

    public string StatusLine => android ? Android.Line : HomeLine.Text ?? string.Empty;

    public string PatchChipText => PatchChipState.Text ?? string.Empty;

    // What a screen reader hears for the chip: "Offline patch: Applied and verified" (the concept's chip has no aria-label, so its name is its whole text).
    public string PatchChipName => AutomationProperties.GetName(PatchChip) ?? string.Empty;

    public bool PatchChipVisible => Chips.IsVisible && PatchChip.IsVisible;

    public bool ProfileChipVisible => Chips.IsVisible && ProfileChip.IsVisible;

    public bool ModeChipVisible => Chips.IsVisible && ModeChip.IsVisible;

    public string ProfileChipText => ProfileChipName.Text ?? string.Empty;

    public string ModeChipText => ModeChipState.Text ?? string.Empty;

    // "Profile: Main"; the chip opens Saves.
    public string ProfileChipAccessibleName => AutomationProperties.GetName(ProfileChip) ?? string.Empty;

    // One sentence per patch state (plan 5.5); the detect failure and the loading state have their own.
    public static string StatusSentence(PatchState state) => state switch
    {
        PatchState.PatchedVerified => "The offline patch is applied and verified. Ready to play.",
        PatchState.PatchedOutdated => "The offline patch is applied but not verified. Open Game files for details.",
        PatchState.Original => "The offline patch is not applied. Open Game files for details.",
        PatchState.Modified => "The game's main file was changed outside the launcher. Open Game files for details.",
        _ => NotFoundLine,
    };

    // null while patch-state runs; otherwise the result of PatchActions.GetPatchState (a failure is a detect failure). A fresh read (null) clears the last summary.
    public void ShowStatus(ActionResult? inspection)
    {
        var patch = inspection?.Ok == true ? inspection.Data?.GetValueOrDefault(PatchActions.PatchKey) as PatchStatus : null;
        windowsLine = inspection is null ? CheckingLine : patch is null ? NotFoundLine : StatusSentence(patch.State);
        sessionSentence = inspection is null ? null : sessionSentence;
        installFolder = inspection is null ? installFolder : (inspection.Ok ? inspection.Data?.GetValueOrDefault(InstallActions.InstallKey) as Install : null)?.Folder;
        bool verified = patch?.State == PatchState.PatchedVerified;
        PatchChipState.Text = patch is null ? string.Empty : GameFilesScreen.TitleOf(patch.State);
        AutomationProperties.SetName(PatchChip, patch is null ? ChipName : $"{ChipName}: {PatchChipState.Text}");
        PatchChipIcon.Data = this.FindResource(verified ? "IconShield" : "IconAlert") as Geometry;
        PatchChipIcon.Classes.Set(OkClass, verified);
        PatchChipIcon.Classes.Set(WarnClass, !verified);
        hasPatch = patch is not null;
        ShowCluster();
    }

    // The active profile (null while unknown: the chip hides), its portrait (null: the plain disc), whether a leftover session waits for Keep current or
    // Restore backup, and whether the game of that session still runs.
    public void ShowSaves(string? profileName, IImage? portrait, bool recoveryWaiting, bool gameRunning = false)
    {
        hasProfile = profileName is not null;
        ProfileChipName.Text = profileName ?? string.Empty;
        ProfileChipPicture.Source = portrait;
        ProfileChipPicture.IsVisible = portrait is not null;
        AutomationProperties.SetName(ProfileChip, hasProfile ? $"{ProfileName}: {profileName}" : ProfileName);
        if (recoveryPending && !recoveryWaiting && !playing)
        {
            // The note was answered: the last summary or refusal was about it, so Home goes back to the patch state.
            (sessionSentence, sessionKept, RepairButton.IsVisible, OpenModsButton.IsVisible) = (null, false, false, false);
        }
        recoveryPending = recoveryWaiting;
        gameStillRunning = recoveryWaiting && gameRunning;
        ShowCluster();
    }

    // The mode chip's words ("Faithful restoration" or "Custom"); null hides it.
    public void ShowMode(string? mode)
    {
        ModeChipState.Text = mode ?? string.Empty;
        ModeChip.IsVisible = mode is not null;
        AutomationProperties.SetName(ModeChip, mode is null ? ModeName : $"{ModeName}: {mode}");
        ShowCluster();
    }

    // The concept's Play sprite, or the vector teal button when the art has none.
    public void ShowSprites(IImage? playButton)
    {
        PlaySprite.Source = playButton;
        PlaySprite.IsVisible = playButton is not null;
        PlayFallback.IsVisible = playButton is null;
    }

    public void SetPlatform(bool isAndroid)
    {
        android = isAndroid;
        ShowCluster();
    }

    // Title size clamp(2.5rem, 5.4vw, 4.6rem) with the top line at half size; the tight line height suits Lithos only (the system font's glyphs would be cut).
    public void FitTitle(double stageWidth)
    {
        double title = Math.Clamp(stageWidth * TitleViewportShare, TitleMinimum, TitleMaximum);
        TitleMain.FontSize = title;
        TitleMain.LineHeight = DataFolderFonts.IsInUse(TitleMain.FontFamily) ? title * TitleLineHeight : double.NaN;
        TitleTop.FontSize = title / 2;
        TitleTop.Margin = new Thickness(0, 0, 0, title / 2 * 0.12);
    }

    // The sentence rule: a refusal or the last summary first (with the recovery follow-up while its kept record waits), else the recovery note, else the patch state.
    private void ShowCluster()
    {
        string recovery = gameStillRunning ? HomeSessionWording.RecoveryRunningLine : RecoveryLine;
        HomeLine.Text = sessionSentence is null ? recoveryPending ? recovery : windowsLine
            : recoveryPending && sessionKept ? HomeSessionWording.WithRecovery(sessionSentence) : sessionSentence;
        WindowsCluster.IsVisible = !android;
        Android.IsVisible = android;
        PatchChip.IsVisible = hasPatch;
        ProfileChip.IsVisible = hasProfile;
        Chips.IsVisible = hasPatch || hasProfile || ModeChip.IsVisible;
        bool busy = playing || repairing;
        PlayButton.IsEnabled = !busy && installFolder is not null;
        AutomationProperties.SetHelpText(PlayButton, busy ? HomeSessionWording.PlayBusyHelp : installFolder is null ? HomeSessionWording.PlayNoInstallHelp : HomeSessionWording.PlayHelp);
        RepairButton.IsEnabled = !busy;
        OpenModsButton.IsEnabled = !busy;
    }

    // Play: one session at a time, on the install the stage found (never a detect of its own). startedWith: how Play was pressed, so focus moves into the
    // session card and back to Play with a focus ring only after a keyboard start.
    public Task PlayAsync(NavigationMethod startedWith = NavigationMethod.Unspecified)
    {
        (this.startedWith, keyboardPress) = (startedWith, false);
        return LastPlay = RunPlayAsync();
    }

    private async Task RunPlayAsync()
    {
        if (playing || repairing || installFolder is null)
        {
            return;
        }
        string folder = installFolder;
        using var source = new CancellationTokenSource();
        forceQuit = source;
        SetSession(true);
        SessionStarted?.Invoke(this, EventArgs.Empty);
        var progress = new Progress<ProgressLine>(ShowStep);
        var session = new Progress<SessionLine>(ShowSessionLine);
        var play = PlayAction;
        ActionResult result = await Task.Run(() => ActionResult.Guarded(() => play(new PlayArguments(folder), progress, session, source.Token), HomeSessionWording.StoppedSentence));
        forceQuit = null;
        if (askingForceQuit)
        {
            DismissAction();
        }
        SetSession(false);
        ShowOutcome(result);
        PlayButton.Focus(startedWith);
        SessionEnded?.Invoke(this, result);
    }

    // While a session runs the idle cluster is hidden (out of the tab order and the UI Automation tree) but its height is kept, so the title
    // does not move; the session card sits in its place.
    private void SetSession(bool on)
    {
        playing = on;
        WindowsCluster.MinHeight = on ? IdleCluster.Bounds.Height : 0;
        IdleCluster.IsVisible = !on;
        Session.IsVisible = on;
        if (on)
        {
            sessionSentence = null;
            (RepairButton.IsVisible, OpenModsButton.IsVisible) = (false, false);
            Session.ShowStarting(HomeSessionWording.StepSentence(PlayActions.CheckingPatchStep));
            Session.Focus(startedWith);
        }
        else
        {
            Session.Stop();
        }
        ShowCluster();
    }

    // Progress lines come before the first session line; a late one (Progress posts) never overwrites the running card.
    private void ShowStep(ProgressLine line)
    {
        if (playing && !Session.IsTicking)
        {
            Session.ShowStarting(HomeSessionWording.StepSentence(line.Step));
        }
    }

    private void ShowSessionLine(SessionLine line)
    {
        if (!playing)
        {
            return;
        }
        if (line.State == SessionState.Running)
        {
            Session.ShowRunning();
            if (Session.IsKeyboardFocusWithin)
            {
                Session.ForceQuit.Focus(startedWith);
            }
        }
        else if (line.State == SessionState.Exited)
        {
            Session.Stop();
        }
    }

    // The summary sentence (and the concept's welcome toast) after a session; the refusal's sentence otherwise, with Repair for PATCH_NOT_READY.
    private void ShowOutcome(ActionResult result)
    {
        var summary = result.Ok ? result.Data?.GetValueOrDefault(PlayActions.SessionKey) as SessionSummary : null;
        sessionSentence = summary is null ? HomeSessionWording.RefusalLine(result) : HomeSessionWording.SummaryLine(summary);
        sessionKept = summary?.SentinelKept == true;
        RepairButton.IsVisible = result.Error?.Code == ErrorCode.PatchNotReady;
        OpenModsButton.IsVisible = HomeSessionWording.NeedsMods(result.Error?.Code);
        if (summary is not null)
        {
            ToastAction(HomeSessionWording.WelcomeToast);
        }
        ShowCluster();
    }

    // Force quit asks first (rust "Force quit", Cancel focused); only a confirmed answer while the same session still runs ends the game.
    private async Task AskForceQuitAsync()
    {
        CancellationTokenSource? source = forceQuit;
        if (source is null || askingForceQuit || !Session.ForceQuit.IsEnabled)
        {
            return;
        }
        askingForceQuit = true;
        bool confirmed = await ConfirmAction(HomeSessionWording.ForceQuitTitle, HomeSessionWording.ForceQuitBody, HomeSessionWording.ForceQuitConfirm, true);
        askingForceQuit = false;
        if (confirmed && ReferenceEquals(source, forceQuit))
        {
            Session.ShowForcing();
            source.Cancel();
        }
    }

    // Home's one Repair button after PATCH_NOT_READY: the same repair Game files runs, then the stage reads the patch state again.
    public Task RepairAsync() => LastRepair = RunRepairAsync();

    private async Task RunRepairAsync()
    {
        if (playing || repairing || installFolder is null)
        {
            return;
        }
        string folder = installFolder;
        repairing = true;
        sessionSentence = HomeSessionWording.RepairingLine;
        ShowCluster();
        var progress = new Progress<ProgressLine>(line => ShowRepairStep(line));
        var repair = RepairAction;
        ActionResult result = await Task.Run(() => ActionResult.Guarded(() => repair(folder, progress), HomeSessionWording.StoppedSentence));
        repairing = false;
        (string line, string? toast) = result.Ok ? GameFilesPatchWording.OperationOutcome(result, PatchOperation.Repair) : (HomeSessionWording.RefusalLine(result), null);
        sessionSentence = toast is null ? line : null;
        RepairButton.IsVisible = !result.Ok;
        ShowCluster();
        if (toast is not null)
        {
            ToastAction(toast);
        }
        PatchRepaired?.Invoke(this, folder);
    }

    private void ShowRepairStep(ProgressLine line)
    {
        if (repairing)
        {
            sessionSentence = GameFilesPatchWording.StepSentence(PatchOperation.Repair, line.Step);
            ShowCluster();
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: the stage, launcher/App/MainWindow.axaml.cs, calls ShowStatus, ShowSaves, ShowMode, ShowSprites, SetPlatform and FitTitle and sets the sheet and the toast; the Android cluster is launcher/App/Screens/HomeAndroidSection.axaml)
}
