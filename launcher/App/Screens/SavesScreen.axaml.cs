// FILE: launcher/App/Screens/SavesScreen.axaml.cs
// WHAT: The Saves screen's behaviour (BUILD_PROMPT 5.3): reads the profiles, the active profile's backups, the recovery report and the save tests' latest ledger rows off the UI thread; runs every save and profile operation (Back up now, Reset save, Restore, New profile, Switch, Rename, Duplicate, Delete, Restore deleted, Remove for good, Keep current, Restore backup) one at a time off the UI thread, asking the stage's sheet first where it must, with the progress steps and a plain result in the status line of the part that started it and a toast on success; shows the crash-recovery note only while a leftover session sentinel waits for the user's choice; and tells the stage when anything changed so Home follows.
// ROLE: Screens
// TALKS TO: launcher/App/Screens/SavesScreen.axaml, launcher/App/Screens/SavesProfilesSection.axaml, launcher/App/Screens/SavesProfilesSection.axaml.cs, launcher/App/Screens/SavesBackupsSection.axaml, launcher/App/Screens/SavesBackupsSection.axaml.cs, launcher/App/Screens/SavesProfilesWording.cs, launcher/App/Screens/SavesBackupsWording.cs, launcher/App/Design/PanelItem.cs, launcher/App/Design/Toast.cs, launcher/Core/Actions/SavesActions.cs, launcher/Core/Actions/ProfilesActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Shapes/ProfileEntry.cs, launcher/Core/Shapes/DeletedProfileEntry.cs, launcher/Core/Shapes/SaveBackupEntry.cs, launcher/Core/Shapes/RecoveryReport.cs, launcher/Core/Shapes/RecoveryChoice.cs, launcher/Core/Shapes/LedgerEntry.cs, launcher/Core/Shapes/SaveListArguments.cs, launcher/Core/Shapes/SaveBackupArguments.cs, launcher/Core/Shapes/SaveRestoreArguments.cs, launcher/Core/Shapes/SaveResetArguments.cs, launcher/Core/Shapes/RecoverArguments.cs, launcher/Core/Shapes/ProfileNameArguments.cs, launcher/Core/Shapes/ProfileArguments.cs, launcher/Core/Shapes/DeletedProfileArguments.cs, launcher/App/Screens/SavesWording.cs
// EDIT HERE: every action is a settable Func so the headless tests never touch a save; the recovery and integrity sentences are in SETUP, the sections' sentences in their Wording files; the rows are built with launcher/App/Design/PanelItem.cs.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Media;
using EEH.Core.Actions;
using EEH.Core.Shapes;
using EEH.Launcher.Design;

namespace EEH.Launcher.Screens;

public partial class SavesScreen : UserControl
{

    private IReadOnlyList<ProfileEntry> profiles = [];
    private IReadOnlyList<IImage?> portraits = [null, null, null];
    private RecoveryReport? recovery;
    private string? installFolder;
    private TextBlock? runningStatus;
    private bool running;
    private int loadGeneration;
    private int integrityGeneration;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public SavesScreen()
    {
        InitializeComponent();
        Profiles.CreateChosen += (sender, _) => LastOperation = CreateAsync((Button)sender!);
        Profiles.SwitchChosen += (sender, profile) => LastOperation = SwitchAsync((Button)sender!, profile);
        Profiles.RenameChosen += (sender, profile) => LastOperation = RenameAsync((Button)sender!, profile);
        Profiles.DuplicateChosen += (sender, profile) => LastOperation = DuplicateAsync((Button)sender!, profile);
        Profiles.DeleteChosen += (sender, profile) => LastOperation = DeleteAsync((Button)sender!, profile);
        Profiles.RestoreChosen += (sender, entry) => LastOperation = RestoreDeletedAsync((Button)sender!, entry);
        Profiles.PurgeChosen += (sender, entry) => LastOperation = PurgeAsync((Button)sender!, entry);
        Backups.BackUpChosen += (sender, _) => LastOperation = BackUpAsync((Button)sender!);
        Backups.ResetChosen += (sender, _) => LastOperation = ResetAsync((Button)sender!);
        Backups.RestoreChosen += (sender, entry) => LastOperation = RestoreAsync((Button)sender!, entry);
        KeepButton.Click += (_, _) => LastOperation = RecoverAsync(KeepButton, RecoveryChoice.Keep);
        RestoreBackupButton.Click += (_, _) => LastOperation = RecoverAsync(RestoreBackupButton, RecoveryChoice.Restore);
        ShowIntegrity(null);
    }

    // Raised after every load (start-up, opening the screen, after each operation): the stage shows the active profile and the recovery state on Home.
    public event EventHandler? SavesChanged;

    // The actions; the headless tests replace each one. They run on a worker thread. RecoverAction with a null choice only reports.
    public Func<ActionResult> ListProfilesAction { get; set; } = () => ProfilesActions.List();

    public Func<ActionResult> ListBackupsAction { get; set; } = () => SavesActions.ListBackups(new SaveListArguments());

    public Func<RecoveryChoice?, IProgress<ProgressLine>?, ActionResult> RecoverAction { get; set; } = (choice, progress) => SavesActions.Recover(new RecoverArguments(choice), progress);

    public Func<string?, ActionResult> ReadIntegrityAction { get; set; } = folder => SavesActions.ReadIntegrity(folder);

    public Func<IProgress<ProgressLine>, ActionResult> BackUpAction { get; set; } = progress => SavesActions.BackUp(new SaveBackupArguments(), progress);

    public Func<IProgress<ProgressLine>, ActionResult> ResetAction { get; set; } = progress => SavesActions.Reset(new SaveResetArguments(), progress);

    public Func<string, IProgress<ProgressLine>, ActionResult> RestoreAction { get; set; } = (id, progress) => SavesActions.Restore(new SaveRestoreArguments(Backup: id), progress);

    public Func<IProgress<ProgressLine>, ActionResult> CreateProfileAction { get; set; } = progress => ProfilesActions.Create(new ProfileNameArguments(), progress);

    public Func<string, string, IProgress<ProgressLine>, ActionResult> RenameProfileAction { get; set; } = (id, name, progress) => ProfilesActions.Rename(new ProfileNameArguments(id, name), progress);

    public Func<string, string, IProgress<ProgressLine>, ActionResult> DuplicateProfileAction { get; set; } = (id, name, progress) => ProfilesActions.Duplicate(new ProfileNameArguments(id, name), progress);

    public Func<string, IProgress<ProgressLine>, ActionResult> SwitchProfileAction { get; set; } = (id, progress) => ProfilesActions.Switch(new ProfileArguments(id), progress);

    public Func<string, IProgress<ProgressLine>, ActionResult> DeleteProfileAction { get; set; } = (id, progress) => ProfilesActions.Delete(new ProfileArguments(id), progress);

    public Func<string, IProgress<ProgressLine>, ActionResult> RestoreDeletedAction { get; set; } = (backup, progress) => ProfilesActions.RestoreDeleted(new DeletedProfileArguments(backup), progress);

    public Func<string, IProgress<ProgressLine>, ActionResult> PurgeAction { get; set; } = (backup, progress) => ProfilesActions.Purge(new DeletedProfileArguments(backup), progress);

    // The stage's sheet (title, body, confirm word, destructive) and its name variant; until the stage sets them nothing is ever confirmed.
    public Func<string, string, string, bool, Task<bool>> ConfirmAction { get; set; } = (_, _, _, _) => Task.FromResult(false);

    public Func<string, string, string, string, string, int, Task<string?>> AskNameAction { get; set; } = (_, _, _, _, _, _) => Task.FromResult<string?>(null);

    // The stage's toast stack.
    public Action<string> ToastAction { get; set; } = _ => { };

    public SavesProfilesSection ProfilesSection => Profiles;

    public SavesBackupsSection BackupsSection => Backups;

    // The last load, the last integrity read and the last operation started from a button (the headless tests wait for them).
    public Task Loading { get; private set; } = Task.CompletedTask;

    public Task IntegrityLoading { get; private set; } = Task.CompletedTask;

    public Task LastOperation { get; private set; } = Task.CompletedTask;

    public bool IsRunning => running;

    public ProfileEntry? ActiveProfile => profiles.FirstOrDefault(profile => profile.Active);

    public IImage? ActivePortrait => ActiveProfile is ProfileEntry active ? portraits[SavesProfilesSection.PortraitIndex(profiles, active.Id)] : null;

    // A leftover session sentinel waits for Keep current or Restore backup (Home says so too).
    public bool IsRecoveryPending => recovery?.Pending == true;

    // The leftover record is a Play session's and its game still runs (Restore backup waits until it closes).
    public bool IsGameStillRunning => IsRecoveryPending && recovery!.GameRunning == true;

    // The install the stage found; the Save integrity rows are its restoration ledger's. A new folder reads them again.
    public string? InstallFolder
    {
        get => installFolder;
        set
        {
            if (value != installFolder)
            {
                installFolder = value;
                IntegrityLoading = LoadIntegrityAsync();
            }
        }
    }

    // The three hero portraits from the art (warrior, knight, ranger).
    public void SetPortraits(IReadOnlyList<IImage?> pictures)
    {
        portraits = pictures.Count == 3 ? pictures : [null, null, null];
        Profiles.SetPortraits(portraits);
    }

    // Reads everything again (the stage calls it at start-up and when the screen opens; every operation calls it when it ends).
    public Task RefreshAsync()
    {
        Loading = LoadAsync();
        IntegrityLoading = LoadIntegrityAsync();
        return Task.WhenAll(Loading, IntegrityLoading);
    }

    // profile-list, save-list and the recovery report in one worker run; only the newest load is shown.
    private async Task LoadAsync()
    {
        int mine = ++loadGeneration;
        Func<ActionResult> listProfiles = ListProfilesAction;
        Func<ActionResult> listBackups = ListBackupsAction;
        Func<RecoveryChoice?, IProgress<ProgressLine>?, ActionResult> recover = RecoverAction;
        (ActionResult listed, ActionResult backed, ActionResult report) = await Task.Run(() => (ActionResult.Guarded(listProfiles, SavesWording.StoppedSentence), ActionResult.Guarded(listBackups, SavesWording.StoppedSentence), ActionResult.Guarded(() => recover(null, null), SavesWording.StoppedSentence)));
        if (mine != loadGeneration)
        {
            return;
        }
        profiles = ListOf<ProfileEntry>(listed, ProfilesActions.ProfilesKey);
        Profiles.Show(profiles, ListOf<DeletedProfileEntry>(listed, ProfilesActions.DeletedKey), listed.Ok ? null : listed.Error?.Message);
        Backups.Show(ListOf<SaveBackupEntry>(backed, SavesActions.BackupsKey), backed.Ok ? null : backed.Error?.Message);
        ShowRecovery(report.Ok ? report.Data?.GetValueOrDefault(SavesActions.RecoveryKey) as RecoveryReport : null);
        SavesChanged?.Invoke(this, EventArgs.Empty);
    }

    private static IReadOnlyList<T> ListOf<T>(ActionResult result, string key) => result.Ok && result.Data?.GetValueOrDefault(key) is IReadOnlyList<T> found ? found : [];

    // The concept's crash note while a sentinel waits (Restore backup only when its backup is intact; otherwise why not); a plain note while another
    // process holds the session lock; nothing otherwise.
    private void ShowRecovery(RecoveryReport? report)
    {
        recovery = report;
        bool pending = report?.Pending == true;
        bool stillRunning = pending && report!.GameRunning == true;
        bool restorable = pending && !stillRunning && report!.Backup?.Intact == true;
        RecoveryNote.IsVisible = pending || report?.InProgress == true;
        RecoveryTitle.Text = pending ? SavesWording.PendingTitle : SavesWording.InProgressTitle;
        RecoveryText.Text = stillRunning ? SavesWording.GameRunningText : restorable ? SavesWording.PendingText : pending ? SavesWording.NoBackupLine(report!.Backup?.Problem) : string.Empty;
        RecoveryText.IsVisible = pending;
        RecoveryButtons.IsVisible = pending;
        Profiles.IsRecoveryPending = pending;
        Backups.IsRecoveryPending = pending;
        RestoreBackupButton.IsVisible = restorable;
        Profiles.SetHeadGap(RecoveryNote.IsVisible ? 24 : 8);
    }

    private async Task LoadIntegrityAsync()
    {
        int mine = ++integrityGeneration;
        string? folder = installFolder;
        Func<string?, ActionResult> read = ReadIntegrityAction;
        ActionResult? rows = folder is null ? null : await Task.Run(() => ActionResult.Guarded(() => read(folder), SavesWording.StoppedSentence));
        if (mine == integrityGeneration)
        {
            ShowIntegrity(rows);
        }
    }

    // The concept's integrity rows: check or alert, the label, "Test <id>, run <run>", Passed or Failed; null while no install is known.
    private void ShowIntegrity(ActionResult? result)
    {
        IntegrityList.Children.Clear();
        IReadOnlyList<LedgerEntry> rows = result is null ? [] : ListOf<LedgerEntry>(result, SavesActions.RowsKey);
        foreach (LedgerEntry row in rows)
        {
            string tone = row.Passed ? "ok" : "bad";
            string line = row.Run is null ? $"Test {row.Test}" : $"Test {row.Test}, run {row.Run}";
            IntegrityList.Children.Add(PanelItem.Build(PanelItem.Icon(this, row.Passed ? "IconCheck" : "IconAlert", tone), SavesWording.IntegrityLabel(row.Test), line,
                PanelItem.Badge(row.Passed ? "Passed" : "Failed", tone)));
        }
        if (rows.Count == 0)
        {
            string line = result is null ? SavesWording.NoInstallLine : result.Ok ? SavesWording.NoResultsLine : result.Error?.Message ?? SavesWording.NoResultsLine;
            IntegrityList.Children.Add(PanelItem.Build(null, SavesWording.NoResultsTitle, line, null));
        }
    }

    public Task BackUpAsync(Button trigger) =>
        RunAsync(Backups.StatusLine, trigger, SavesWording.StepSentence(SavesActions.BackingUpStep), progress => BackUpAction(progress), SavesBackupsWording.BackedUp);

    // Reset asks first (rust "Reset save", Cancel focused); it always backs up first, so it is undone by restoring that backup.
    public async Task ResetAsync(Button trigger)
    {
        if (running || !await ConfirmAction(SavesBackupsWording.ResetTitle, SavesBackupsWording.ResetBody, SavesBackupsWording.ResetConfirm, true))
        {
            return;
        }
        await RunAsync(Backups.StatusLine, trigger, SavesWording.StepSentence(SavesActions.BackingUpStep), progress => ResetAction(progress), SavesBackupsWording.WasReset);
    }

    // Restore asks first, as in the concept (teal "Restore": the current save is backed up first, then replaced).
    public async Task RestoreAsync(Button trigger, SaveBackupEntry entry)
    {
        if (running || !await ConfirmAction(SavesBackupsWording.RestoreTitle, SavesBackupsWording.RestoreBody(entry), SavesBackupsWording.RestoreConfirm, false))
        {
            return;
        }
        await RunAsync(Backups.StatusLine, trigger, SavesWording.StepSentence(SavesActions.BackingUpStep), progress => RestoreAction(entry.Id, progress),
            result => SavesBackupsWording.Restored(result, entry));
    }

    // Keep current or Restore backup: the user's answer to the crash note (start-up only reports; nothing is ever restored silently). The steps and the
    // result go to the save section's status line, which stays visible when the note goes away.
    public Task RecoverAsync(Button trigger, RecoveryChoice choice) => RunAsync(Backups.StatusLine, trigger,
        SavesWording.StepSentence(choice == RecoveryChoice.Keep ? SavesActions.CheckingBackupStep : SavesActions.BackingUpStep),
        progress => RecoverAction(choice, progress), _ => choice == RecoveryChoice.Keep ? (SavesWording.KeptLine, SavesWording.KeptToast) : (SavesWording.RecoveredLine, SavesWording.RecoveredToast));

    public Task CreateAsync(Button trigger) => RunAsync(Profiles.StatusLine, trigger, SavesWording.CreatingLine, progress => CreateProfileAction(progress), SavesProfilesWording.Created);

    // Switch writes the live save (a backup is taken first); no sheet, as in the concept.
    public Task SwitchAsync(Button trigger, ProfileEntry profile)
    {
        string left = ActiveProfile?.Name ?? string.Empty;
        return RunAsync(Profiles.StatusLine, trigger, SavesWording.StepSentence(SavesActions.BackingUpStep), progress => SwitchProfileAction(profile.Id, progress),
            result => SavesProfilesWording.Switched(result, left));
    }

    public async Task RenameAsync(Button trigger, ProfileEntry profile)
    {
        string? name = running ? null : await AskNameAction(SavesProfilesWording.RenameTitle(profile.Name), SavesProfilesWording.RenameBody,
            SavesProfilesWording.RenameConfirm, SavesProfilesWording.NameField, profile.Name, ProfilesActions.MaximumNameLength);
        if (name is not null && name != profile.Name)
        {
            await RunAsync(Profiles.StatusLine, trigger, SavesWording.RenamingLine, progress => RenameProfileAction(profile.Id, name, progress), SavesProfilesWording.Renamed);
        }
    }

    // The sheet starts from the name the core would give ("<name> (2)").
    public async Task DuplicateAsync(Button trigger, ProfileEntry profile)
    {
        string initial = ProfilesActions.DuplicateNameFor(profile.Name, profiles.Select(other => other.Name).ToList());
        string? name = running ? null : await AskNameAction(SavesProfilesWording.DuplicateTitle(profile.Name), SavesProfilesWording.DuplicateBody,
            SavesProfilesWording.DuplicateConfirm, SavesProfilesWording.NameField, initial, ProfilesActions.MaximumNameLength);
        if (name is not null)
        {
            await RunAsync(Profiles.StatusLine, trigger, SavesWording.StepSentence(SavesActions.CopyingStep), progress => DuplicateProfileAction(profile.Id, name, progress),
                SavesProfilesWording.Duplicated);
        }
    }

    // Delete asks first (rust "Delete profile", Cancel focused); the core keeps a checked final backup before anything is removed.
    public async Task DeleteAsync(Button trigger, ProfileEntry profile)
    {
        if (running || !await ConfirmAction(SavesProfilesWording.DeleteTitle(profile.Name), SavesProfilesWording.DeleteBody, SavesProfilesWording.DeleteConfirm, true))
        {
            return;
        }
        await RunAsync(Profiles.StatusLine, trigger, SavesWording.StepSentence(SavesActions.BackingUpStep), progress => DeleteProfileAction(profile.Id, progress),
            SavesProfilesWording.Deleted);
    }

    public Task RestoreDeletedAsync(Button trigger, DeletedProfileEntry entry) => RunAsync(Profiles.StatusLine, trigger, SavesWording.StepSentence(SavesActions.CopyingStep),
        progress => RestoreDeletedAction(entry.Backup, progress), SavesProfilesWording.Restored);

    // Remove for good asks with its own sheet that says it cannot be undone (BUILD_PROMPT 5.3; not in the concept).
    public async Task PurgeAsync(Button trigger, DeletedProfileEntry entry)
    {
        string name = SavesProfilesWording.DeletedName(entry);
        if (running || !await ConfirmAction(SavesProfilesWording.PurgeTitle(name), SavesProfilesWording.PurgeBody, SavesProfilesWording.PurgeConfirm, true))
        {
            return;
        }
        await RunAsync(Profiles.StatusLine, trigger, SavesWording.PurgingLine, progress => PurgeAction(entry.Backup, progress), _ => SavesProfilesWording.Purged(name));
    }

    // One operation at a time, off the UI thread; its steps and its result go to the status line of the part that started it, a toast follows a success;
    // then everything is read again and the focus goes back to the same button (or its row's successor) for keyboard users.
    private async Task RunAsync(TextBlock status, Button trigger, string firstLine, Func<IProgress<ProgressLine>, ActionResult> work, Func<ActionResult, (string Line, string? Toast)> outcome)
    {
        if (running)
        {
            return;
        }
        string? triggerName = AutomationProperties.GetName(trigger);
        SetRunning(true, trigger, status);
        Announce(status, firstLine);
        var progress = new Progress<ProgressLine>(line => ShowStep(status, line));
        ActionResult result = await Task.Run(() => ActionResult.Guarded(() => work(progress), SavesWording.StoppedSentence));
        SetRunning(false, trigger, null);
        (string line, string? toast) = result.Ok ? outcome(result) : (result.Error?.Message ?? SavesWording.NoResult, null);
        Announce(status, line);
        if (toast is not null)
        {
            ToastAction(toast);
        }
        await RefreshAsync();
        RestoreFocus(triggerName, status == Backups.StatusLine ? Backups.BackUp : Profiles.NewProfile);
    }

    private void SetRunning(bool now, Button trigger, TextBlock? status)
    {
        running = now;
        runningStatus = status;
        AutomationProperties.SetItemStatus(trigger, now ? "Busy" : string.Empty);
        if (now)
        {
            foreach (TextBlock line in new[] { Profiles.StatusLine, Backups.StatusLine })
            {
                Announce(line, string.Empty);
            }
        }
        Profiles.IsIdle = !now;
        Backups.IsIdle = !now;
        KeepButton.IsEnabled = !now;
        RestoreBackupButton.IsEnabled = !now;
    }

    // A progress line after the operation ended (Progress<T> posts late) is dropped, so it never overwrites the result.
    private void ShowStep(TextBlock status, ProgressLine line)
    {
        if (running && runningStatus == status)
        {
            Announce(status, SavesWording.StepSentence(line.Step));
        }
    }

    // A polite live region, hidden while empty and made visible before its text changes, so the change is announced.
    private static void Announce(TextBlock status, string sentence)
    {
        status.IsVisible = sentence.Length > 0;
        status.Text = sentence;
    }

    // The rows were drawn again: focus the button with the same name if it is still there and on, else the part's fixed button.
    private void RestoreFocus(string? name, Button fallback)
    {
        if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is InputElement { IsEffectivelyEnabled: true, IsEffectivelyVisible: true })
        {
            return;
        }
        Button? same = this.GetLogicalDescendants().OfType<Button>().FirstOrDefault(button => button.IsEffectivelyEnabled && button.IsEffectivelyVisible && AutomationProperties.GetName(button) == name);
        (same ?? fallback).Focus(NavigationMethod.Tab);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: the stage, launcher/App/MainWindow.axaml.cs, hosts this screen, calls RefreshAsync and sets the sheet, the toast and the install folder)
}
