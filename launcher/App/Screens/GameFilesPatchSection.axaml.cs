// FILE: launcher/App/Screens/GameFilesPatchSection.axaml.cs
// WHAT: The Game files patch section's behaviour: shows the patch state handed in by the screen, runs Verify, Repair, Remove patch and Roll back off the UI thread with their progress steps and a plain result, asks the stage's sheet before Remove patch (Phase 6: with the switch "Also revert all mods first" while mods own game files) and every Roll back, shows a toast after them, lists the backups (newest first, the restoration's live_* deploy backups included), shows the seconds an operation has run, shows a row for a backup whose record cannot be read, offers the way out of an operation that did not finish, and tells the stage to re-read the patch state after every operation.
// ROLE: Screens
// TALKS TO: launcher/App/Screens/GameFilesPatchSection.axaml, launcher/App/Screens/GameFilesScreen.axaml, launcher/App/Screens/GameFilesScreen.axaml.cs, launcher/App/Design/IconGlyph.cs, launcher/Core/Actions/PatchActions.cs, launcher/Core/Actions/BackupActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/Install.cs, launcher/Core/Shapes/PatchStatus.cs, launcher/Core/Shapes/PatchState.cs, launcher/Core/Shapes/PatchCounts.cs, launcher/Core/Shapes/PatchJournal.cs, launcher/Core/Shapes/PatchOperation.cs, launcher/Core/Shapes/VerifyArguments.cs, launcher/Core/Shapes/RepairArguments.cs, launcher/Core/Shapes/RollbackArguments.cs, launcher/Core/Shapes/RemovePatchArguments.cs, launcher/Core/Shapes/BackupEntry.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/App/Design/Toast.cs, launcher/App/Screens/GameFilesPatchWording.cs
// EDIT HERE: the sentences are in launcher/App/Screens/GameFilesPatchWording.cs; which button is offered in which state is UpdateButtons. Every action is a settable Func so the headless tests never touch a game folder.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using EEH.Core.Actions;
using EEH.Core.Shapes;
using EEH.Launcher.Design;

namespace EEH.Launcher.Screens;

public partial class GameFilesPatchSection : UserControl
{
    private const string ItemClass = "item";
    private static readonly TimeSpan ElapsedTick = TimeSpan.FromSeconds(1);

    private readonly DispatcherTimer elapsedTimer = new() { Interval = ElapsedTick };
    private DateTime runStartedUtc;
    private Install? install;
    private PatchStatus? patch;
    private IReadOnlyList<BackupEntry> backups = [];
    private IReadOnlyList<string> unreadable = [];
    private string? listProblem;
    private string? statusFolder;
    private PatchOperation? operation;
    private bool running;
    private bool blocked;
    private bool focusPending;
    private Button? lastTrigger;
    private int listGeneration;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public GameFilesPatchSection()
    {
        InitializeComponent();
        VerifyButton.Click += async (_, _) => await VerifyAsync();
        RepairButton.Click += async (_, _) => await RepairAsync(RepairButton);
        RemovePatchButton.Click += async (_, _) => await RemovePatchAsync();
        InterruptedRepairButton.Click += async (_, _) => await RepairAsync(InterruptedRepairButton);
        InterruptedRollBackButton.Click += async (_, _) => await RollBackAsync(patch?.Interrupted?.BackupId, InterruptedRollBackButton);
        elapsedTimer.Tick += (_, _) => ShowElapsed();
        Show(null, null, loading: true);
    }

    // Raised with the install folder after every operation (and after Verify, whose record changes the proof); the stage re-reads the patch state.
    public event EventHandler<string>? PatchChanged;

    // Raised when an operation starts (true) and ends (false); the screen disables Change and Check files meanwhile.
    public event EventHandler<bool>? RunningChanged;

    // The actions; the headless tests replace each one. They run on a worker thread.
    public Func<string, IProgress<ProgressLine>, ActionResult> VerifyAction { get; set; } = (folder, progress) => PatchActions.Verify(new VerifyArguments(folder), progress);

    public Func<string, IProgress<ProgressLine>, ActionResult> RepairAction { get; set; } = (folder, progress) => PatchActions.Repair(new RepairArguments(folder), progress);

    // Phase 6: the second argument is the sheet's "Also revert all mods first" switch (remove-patch's revertMods).
    public Func<string, bool, IProgress<ProgressLine>, ActionResult> RemovePatchAction { get; set; } = (folder, revert, progress) => PatchActions.RemovePatch(new RemovePatchArguments(folder, revert), progress);

    public Func<string, string, IProgress<ProgressLine>, ActionResult> RollbackAction { get; set; } = (folder, id, progress) => BackupActions.Rollback(new RollbackArguments(folder, id), progress);

    public Func<string, ActionResult> ListBackupsAction { get; set; } = folder => BackupActions.ListBackups(folder);

    // The stage's sheet (title, body, confirm word, destructive); until the stage sets it nothing is ever confirmed.
    public Func<string, string, string, bool, Task<bool>> ConfirmAction { get; set; } = (_, _, _, _) => Task.FromResult(false);

    // Phase 6: the sheet with one switch (Remove patch's "Also revert all mods first", on), used while mods own game files (ModsApplied, set by the stage).
    public Func<string, string, string, bool, string, bool, Task<(bool Confirmed, bool Option)>> ConfirmWithOptionAction { get; set; } = (_, _, _, _, _, _) => Task.FromResult((false, false));

    public bool ModsApplied { get; set; }

    // The stage's toast stack.
    public Action<string> ToastAction { get; set; } = _ => { };

    public bool IsRunning => running;

    // The last backups list load (the headless tests wait for it).
    public Task BackupsLoading { get; private set; } = Task.CompletedTask;

    // The screen blocks the patch buttons while Check files hashes the same files.
    public bool IsBlocked
    {
        get => blocked;
        set
        {
            blocked = value;
            UpdateButtons();
        }
    }

    // found and status from patch-state; loading while the stage reads it. The status line of the last operation stays for the same install.
    public void Show(Install? found, PatchStatus? status, bool loading)
    {
        if (found is not null && found.Folder != statusFolder)
        {
            Announce(string.Empty);
        }
        install = found;
        patch = found is null ? null : status;
        ShowCard(patch, loading);
        ShowInterrupted(patch?.Interrupted);
        if (found is not null)
        {
            BackupsLoading = LoadBackupsAsync(found.Folder);
        }
        else if (!loading)
        {
            listGeneration++;
            backups = [];
            unreadable = [];
            listProblem = GameFilesPatchWording.NoFolderLine;
            RenderBackups();
        }
        UpdateButtons();
        RestoreFocus();
    }

    private void ShowCard(PatchStatus? status, bool loading)
    {
        PatchTitle.Text = status is not null ? GameFilesScreen.TitleOf(status.State) : loading ? GameFilesPatchWording.CheckingTitle : GameFilesPatchWording.NotCheckedTitle;
        PatchHashes.Text = status is null ? string.Empty : GameFilesPatchWording.HashLine(status);
        PatchHashes.IsVisible = status is not null;
        PatchReason.Text = status?.Reason ?? (loading ? GameFilesPatchWording.ReadingReason : GameFilesPatchWording.NoFolderReason);
        PatchSummary.Text = status?.Counts is PatchCounts counts ? GameFilesPatchWording.CountsText(counts) : string.Empty;
        GameFilesScreen.SetTone(PatchIcon, status?.State switch
        {
            PatchState.PatchedVerified => "ok",
            PatchState.Modified => "bad",
            null => null,
            _ => "warn",
        });
    }

    // The way out of an operation that did not finish: roll back to its backup (when it got that far) or Repair. When it started and what it left are said
    // once, in the patch reason (the Rules sentence); the note only labels the buttons.
    private void ShowInterrupted(PatchJournal? journal)
    {
        InterruptedNote.IsVisible = journal is not null;
        if (journal is null)
        {
            return;
        }
        InterruptedText.Text = GameFilesPatchWording.InterruptedLabel;
        InterruptedRollBackButton.IsVisible = journal.BackupId is not null;
        AutomationProperties.SetName(InterruptedRollBackButton, GameFilesPatchWording.InterruptedRollBackName(journal));
    }

    // A button is offered only when it can do something: no .orig, no patch actions; Repair not on a verified patch (unless an operation was
    // interrupted); Remove patch not when the original is in place without the helper; Roll back not to the files already in place.
    private void UpdateButtons()
    {
        bool idle = !running && !blocked && install is not null && patch is not null;
        bool hasOriginal = patch?.OriginalSha256 is not null;
        bool verified = patch?.State == PatchState.PatchedVerified && patch.Interrupted is null;
        bool removed = patch?.State == PatchState.Original && patch.HelperSha256 is null;
        VerifyButton.IsEnabled = idle && hasOriginal;
        RepairButton.IsEnabled = idle && hasOriginal && !verified;
        RemovePatchButton.IsEnabled = idle && hasOriginal && !removed;
        InterruptedRepairButton.IsEnabled = idle && hasOriginal;
        InterruptedRollBackButton.IsEnabled = idle;
        AutomationProperties.SetHelpText(RepairButton, verified ? GameFilesPatchWording.VerifiedHelp : hasOriginal ? string.Empty : GameFilesPatchWording.NoOriginalHelp);
        AutomationProperties.SetHelpText(RemovePatchButton, removed ? GameFilesPatchWording.RemovedHelp : string.Empty);
        foreach (Button rollBack in BackupList.GetLogicalDescendants().OfType<Button>())
        {
            bool current = rollBack.Tag is BackupEntry entry && IsCurrent(entry);
            rollBack.IsEnabled = idle && rollBack.Tag is BackupEntry && !current;
            AutomationProperties.SetHelpText(rollBack, current ? GameFilesPatchWording.CurrentHelp : string.Empty);
        }
    }

    // The backup holds exactly the files in place now (rolling back to it would change nothing).
    private bool IsCurrent(BackupEntry entry)
    {
        string? assembly = entry.Files.FirstOrDefault(file => file.Name == PatchActions.AssemblyFileName)?.Sha256;
        string? helper = entry.Files.FirstOrDefault(file => file.Name == PatchActions.HelperFileName)?.Sha256;
        return patch is not null && assembly == patch.LiveSha256 && helper == patch.HelperSha256;
    }

    public Task VerifyAsync() => RunAsync(VerifyButton, null, (folder, progress) => VerifyAction(folder, progress), result => (GameFilesPatchWording.VerifyOutcome(result), null));

    public Task RepairAsync(Button trigger) =>
        RunAsync(trigger, PatchOperation.Repair, (folder, progress) => RepairAction(folder, progress), result => GameFilesPatchWording.OperationOutcome(result, PatchOperation.Repair));

    // Remove patch asks first (rust confirm), then puts the original back.
    public async Task RemovePatchAsync()
    {
        if (!CanStart())
        {
            return;
        }
        (bool confirmed, bool revert) = ModsApplied
            ? await ConfirmWithOptionAction(GameFilesPatchWording.RemoveTitle, GameFilesPatchWording.RemoveBody, GameFilesPatchWording.RemoveConfirm, true, GameFilesPatchWording.RevertModsOption, true)
            : (await ConfirmAction(GameFilesPatchWording.RemoveTitle, GameFilesPatchWording.RemoveBody, GameFilesPatchWording.RemoveConfirm, true), false);
        if (!confirmed)
        {
            return;
        }
        await RunAsync(RemovePatchButton, PatchOperation.RemovePatch, (folder, progress) => RemovePatchAction(folder, revert, progress),
            result => GameFilesPatchWording.OperationOutcome(result, PatchOperation.RemovePatch));
    }

    // Roll back to one backup: asks first (rust confirm, a deviation from the concept's teal), then puts its files back.
    public async Task RollBackAsync(string? id, Button trigger)
    {
        BackupEntry? entry = backups.FirstOrDefault(backup => backup.Id == id);
        string title = entry is null ? id ?? string.Empty : GameFilesPatchWording.BackupTitle(entry);
        if (id is null || !CanStart() || !await ConfirmAction(GameFilesPatchWording.RollBackTitle, GameFilesPatchWording.RollBackBodyFor(title), "Roll back", true))
        {
            return;
        }
        await RunAsync(trigger, PatchOperation.Rollback, (folder, progress) => RollbackAction(folder, id, progress),
            result => GameFilesPatchWording.OperationOutcome(result, PatchOperation.Rollback));
    }

    private bool CanStart() => install is not null && !running && !blocked;

    // One operation at a time, off the UI thread; progress lines arrive on the UI thread. The result is announced, then the stage re-reads the state.
    private async Task RunAsync(Button trigger, PatchOperation? kind, Func<string, IProgress<ProgressLine>, ActionResult> work, Func<ActionResult, (string Line, string? Toast)> outcome)
    {
        if (!CanStart())
        {
            return;
        }
        string folder = install!.Folder;
        SetRunning(true, trigger, kind);
        Announce(GameFilesPatchWording.StepSentence(kind, kind == PatchOperation.Rollback ? PatchActions.CheckingBackupStep : PatchActions.PatchingStep));
        var progress = new Progress<ProgressLine>(line => ShowStep(kind, line));
        ActionResult result = await Task.Run(() => ActionResult.Guarded(() => work(folder, progress), GameFilesPatchWording.StoppedSentence));
        SetRunning(false, trigger, null);
        statusFolder = folder;
        (string line, string? toast) = result.Ok ? outcome(result) : (result.Error?.Message ?? GameFilesPatchWording.NoResult, null);
        Announce(line);
        if (toast is not null)
        {
            ToastAction(toast);
        }
        focusPending = true;
        PatchChanged?.Invoke(this, folder);
        RestoreFocus();
    }

    private void SetRunning(bool now, Button trigger, PatchOperation? kind)
    {
        running = now;
        operation = kind;
        lastTrigger = trigger;
        AutomationProperties.SetItemStatus(trigger, now ? "Busy" : string.Empty);
        runStartedUtc = DateTime.UtcNow;
        OperationElapsed.IsVisible = now;
        OperationElapsed.Text = now ? GameFilesPatchWording.ElapsedText(0) : string.Empty;
        if (now)
        {
            elapsedTimer.Start();
        }
        else
        {
            elapsedTimer.Stop();
        }
        UpdateButtons();
        RunningChanged?.Invoke(this, now);
    }

    // The seconds since the operation started (not a live region: a screen reader is not told every second, only the steps and the result).
    private void ShowElapsed()
    {
        if (running)
        {
            OperationElapsed.Text = GameFilesPatchWording.ElapsedText((int)(DateTime.UtcNow - runStartedUtc).TotalSeconds);
        }
    }

    // A progress line after the operation ended (Progress<T> posts late) is dropped, so it never overwrites the result.
    private void ShowStep(PatchOperation? kind, ProgressLine line)
    {
        if (running && operation == kind)
        {
            Announce(GameFilesPatchWording.StepSentence(kind, line.Step));
        }
    }

    private async Task LoadBackupsAsync(string folder)
    {
        int mine = ++listGeneration;
        Func<string, ActionResult> list = ListBackupsAction;
        ActionResult result = await Task.Run(() => ActionResult.Guarded(() => list(folder), GameFilesPatchWording.StoppedSentence));
        if (mine != listGeneration)
        {
            return;
        }
        backups = result.Ok && result.Data?.GetValueOrDefault(BackupActions.BackupsKey) is IReadOnlyList<BackupEntry> found ? found : [];
        unreadable = result.Ok && result.Data?.GetValueOrDefault(BackupActions.UnreadableKey) is IReadOnlyList<string> damaged ? damaged : [];
        listProblem = result.Ok ? null : result.Error?.Message;
        RenderBackups();
        UpdateButtons();
        RestoreFocus();
        focusPending = false;
    }

    private void RenderBackups()
    {
        BackupList.Children.Clear();
        if (backups.Count == 0 && unreadable.Count == 0)
        {
            BackupList.Children.Add(TextRow(listProblem is null ? GameFilesPatchWording.NoBackupsTitle : GameFilesPatchWording.NoListTitle, listProblem ?? GameFilesPatchWording.NoBackupsLine));
            return;
        }
        foreach (BackupEntry entry in backups)
        {
            BackupList.Children.Add(BackupRow(entry));
        }
        foreach (string id in unreadable)
        {
            (string title, string line) = GameFilesPatchWording.UnreadableBackup(id);
            BackupList.Children.Add(TextRow(title, line));
        }
    }

    private Border BackupRow(BackupEntry entry)
    {
        string title = GameFilesPatchWording.BackupTitle(entry);
        var button = new Button { Content = "Roll back", Tag = entry, Margin = new Thickness(12, 0, 0, 0) };
        button.Classes.Add("btn");
        AutomationProperties.SetName(button, GameFilesPatchWording.RollBackName(title));
        button.Click += async (_, _) => await RollBackAsync(entry.Id, button);
        DockPanel.SetDock(button, Dock.Right);
        var icon = new Border { Child = new IconGlyph { Data = this.FindResource("IconUndo") as Geometry } };
        icon.Classes.Add("ico");
        DockPanel.SetDock(icon, Dock.Left);
        var row = TextRow(title, GameFilesPatchWording.BackupLine(entry) + (IsCurrent(entry) ? GameFilesPatchWording.CurrentNote : string.Empty),
            GameFilesPatchWording.RolledBackToLine(entry, backups));
        var dock = (DockPanel)row.Child!;
        dock.Children.Insert(0, button);
        dock.Children.Insert(0, icon);
        return row;
    }

    // A list row: the title, its line, and an optional second line (where a roll back's backup rolled back to).
    private static Border TextRow(string title, string line, string? note = null)
    {
        var heading = new TextBlock { Text = title };
        heading.Classes.Add("item-title");
        var sub = new TextBlock { Text = line };
        sub.Classes.Add("item-sub");
        var words = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Children = { heading, sub } };
        if (note is not null)
        {
            var second = new TextBlock { Text = note };
            second.Classes.Add("item-sub");
            words.Children.Add(second);
        }
        var row = new Border { Child = new DockPanel { Children = { words } } };
        row.Classes.Add(ItemClass);
        return row;
    }

    // Sets the status line (a polite live region, so a screen reader reads each step and the result once); hidden while empty, so it leaves no blank
    // line. It is made visible before its text changes, so the change is announced.
    private void Announce(string sentence)
    {
        OperationStatus.IsVisible = sentence.Length > 0;
        OperationStatus.Text = sentence;
    }

    // After an operation the focus goes back to the button that started it, or to Verify when that button is now off (keyboard users keep their place).
    // Checked again after the stage's refresh and after the list is drawn again (both can disable or replace the focused button); the list load ends it.
    private void RestoreFocus()
    {
        if (!focusPending || running || install is null)
        {
            return;
        }
        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as InputElement;
        if (focused is { IsEffectivelyEnabled: true, IsEffectivelyVisible: true })
        {
            return;
        }
        Button target = lastTrigger is { IsEffectivelyEnabled: true, IsEffectivelyVisible: true } ? lastTrigger : VerifyButton;
        target.Focus(NavigationMethod.Tab);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: launcher/App/Screens/GameFilesScreen.axaml.cs hosts this section and calls Show)
}
