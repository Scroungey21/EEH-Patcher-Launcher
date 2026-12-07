// FILE: launcher/Tests/Screens/SavesScreenTests.cs
// WHAT: Headless tests of the Saves screen with stubbed save and profile actions (no save, profile store or registry key is ever touched): the profile rows with their portraits and Active badge, Delete off on the active and on the last profile with its reason, the Deleted profiles list, every sheet (Delete, Remove for good, Reset save, Restore, Rename, Duplicate) and nothing run on Cancel, the progress steps with every button off and late progress dropped, plain results and toasts, GAME_RUNNING shown as the core words it, an exception shown as stopped, one operation at a time, the crash-recovery note with Keep current and Restore backup (and without Restore backup when its backup is damaged), and the Save integrity rows.
// ROLE: Tests
// TALKS TO: launcher/App/Screens/SavesScreen.axaml, launcher/App/Screens/SavesScreen.axaml.cs, launcher/App/Screens/SavesProfilesSection.axaml, launcher/App/Screens/SavesProfilesSection.axaml.cs, launcher/App/Screens/SavesProfilesWording.cs, launcher/App/Screens/SavesBackupsWording.cs, launcher/App/Design/Spring.cs, launcher/Tests/Screens/GameFilesScreenTests.cs, launcher/Core/Actions/SavesActions.cs, launcher/Core/Actions/ProfilesActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Shapes/ProfileEntry.cs, launcher/Core/Shapes/DeletedProfileEntry.cs, launcher/Core/Shapes/SaveBackupEntry.cs, launcher/Core/Shapes/SaveBackupReason.cs, launcher/Core/Shapes/SaveOperationResult.cs, launcher/Core/Shapes/SaveOperation.cs, launcher/Core/Shapes/SaveFingerprint.cs, launcher/Core/Shapes/RecoveryReport.cs, launcher/Core/Shapes/RecoveryChoice.cs, launcher/Core/Shapes/LedgerEntry.cs, launcher/App/Screens/SavesWording.cs
// EDIT HERE: StubActions makes every write action fail the test unless a test opts in; the lists default to Main (active) and Second, with one backup and no deleted profile.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using EEH.Core.Actions;
using EEH.Core.Shapes;
using EEH.Launcher.Design;
using EEH.Launcher.Screens;
using Xunit;

namespace EEH.Tests;

public sealed class SavesScreenTests
{
    // Times show in the user's own format (SavesWording.TimeText), so the expected lines are built the same way.
    private static readonly string At1830 = SavesWording.TimeText(new DateTime(2026, 12, 6, 18, 30, 5));
    private static readonly string At1900 = SavesWording.TimeText(new DateTime(2026, 12, 6, 19, 0, 5));
    private static readonly string At1200 = SavesWording.TimeText(new DateTime(2026, 12, 5, 12, 0, 0));

    private static readonly DateTimeOffset Made = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTime BackupTime = new(2026, 12, 6, 18, 30, 5);
    private static readonly SaveFingerprint Print = new(true, 959, "A", "B", "C");
    private static readonly ProfileEntry Main = new("main", "Main", Made, true, false, 3);
    private static readonly ProfileEntry Second = new("p2", "Second", Made.AddDays(1), false, true, 0);
    private static readonly SaveBackupEntry Manual = new("20261206_183005", "main", BackupTime, SaveBackupReason.Manual, "C:\\eeh-no-such-backups\\1", Print, true, null);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // Every write fails the test when called; the lists and the recovery report answer from the arguments; integrity has no rows.
    public static void StubActions(SavesScreen screen, IReadOnlyList<ProfileEntry>? profiles = null, IReadOnlyList<SaveBackupEntry>? backups = null,
        IReadOnlyList<DeletedProfileEntry>? deleted = null, RecoveryReport? report = null)
    {
        screen.ListProfilesAction = () => Lists(profiles ?? [Main, Second], deleted ?? []);
        screen.ListBackupsAction = () => ActionResult.Success(new Dictionary<string, object?> { [SavesActions.BackupsKey] = backups ?? [Manual] });
        screen.RecoverAction = (choice, _) => choice is null ? Report(report ?? new RecoveryReport(false, false, null, null, null)) : throw new Xunit.Sdk.XunitException("Recover was not stubbed");
        screen.ReadIntegrityAction = _ => ActionResult.Success(new Dictionary<string, object?> { [SavesActions.RowsKey] = Array.Empty<LedgerEntry>() });
        screen.BackUpAction = _ => throw new Xunit.Sdk.XunitException("Back up was not stubbed");
        screen.ResetAction = _ => throw new Xunit.Sdk.XunitException("Reset was not stubbed");
        screen.RestoreAction = (_, _) => throw new Xunit.Sdk.XunitException("Restore was not stubbed");
        screen.CreateProfileAction = _ => throw new Xunit.Sdk.XunitException("Create was not stubbed");
        screen.RenameProfileAction = (_, _, _) => throw new Xunit.Sdk.XunitException("Rename was not stubbed");
        screen.DuplicateProfileAction = (_, _, _) => throw new Xunit.Sdk.XunitException("Duplicate was not stubbed");
        screen.SwitchProfileAction = (_, _) => throw new Xunit.Sdk.XunitException("Switch was not stubbed");
        screen.DeleteProfileAction = (_, _) => throw new Xunit.Sdk.XunitException("Delete was not stubbed");
        screen.RestoreDeletedAction = (_, _) => throw new Xunit.Sdk.XunitException("Restore deleted was not stubbed");
        screen.PurgeAction = (_, _) => throw new Xunit.Sdk.XunitException("Remove for good was not stubbed");
        screen.ConfirmAction = (_, _, _, _) => throw new Xunit.Sdk.XunitException("the sheet was not stubbed");
        screen.AskNameAction = (_, _, _, _, _, _) => throw new Xunit.Sdk.XunitException("the name sheet was not stubbed");
    }

    private static ActionResult Lists(IReadOnlyList<ProfileEntry> profiles, IReadOnlyList<DeletedProfileEntry> deleted) => ActionResult.Success(new Dictionary<string, object?>
    {
        [ProfilesActions.ProfilesKey] = profiles,
        [ProfilesActions.ActiveProfileKey] = profiles.FirstOrDefault(profile => profile.Active)?.Id,
        [ProfilesActions.DeletedKey] = deleted,
    });

    private static ActionResult Report(RecoveryReport report) => ActionResult.Success(new Dictionary<string, object?> { [SavesActions.RecoveryKey] = report });

    private static ActionResult Operation(SaveOperation kind, SaveBackupEntry? backup, params string[] pruned) =>
        ActionResult.Success(new Dictionary<string, object?> { [SavesActions.OperationKey] = new SaveOperationResult(kind, "main", backup, Print, Print, null, pruned) });

    private static ActionResult ProfileResult(ProfileEntry entry) => ActionResult.Success(new Dictionary<string, object?> { [ProfilesActions.ProfileKey] = entry });

    private static SavesScreen Open(IReadOnlyList<ProfileEntry>? profiles = null, IReadOnlyList<SaveBackupEntry>? backups = null,
        IReadOnlyList<DeletedProfileEntry>? deleted = null, RecoveryReport? report = null)
    {
        var screen = new SavesScreen();
        StubActions(screen, profiles, backups, deleted, report);
        var window = new Window { Width = 1080, Height = 900, Content = new ScrollViewer { Content = screen } };
        Spring.SetReducedMotion(window, true);
        window.Show();
        GameFilesScreenTests.Wait(screen.RefreshAsync());
        return screen;
    }

    private static Button ButtonNamed(Control root, string name) =>
        root.GetLogicalDescendants().OfType<Button>().FirstOrDefault(button => AutomationProperties.GetName(button) == name)
            ?? throw new Xunit.Sdk.XunitException($"no button named {name}");

    private static T Named<T>(SavesScreen screen, string name) where T : Control =>
        screen.FindControl<T>(name) ?? screen.ProfilesSection.FindControl<T>(name) ?? screen.BackupsSection.FindControl<T>(name)
            ?? throw new Xunit.Sdk.XunitException($"Saves has no {typeof(T).Name} named {name}");

    private static List<string> Texts(Control root) => root.GetLogicalDescendants().OfType<TextBlock>().Select(text => text.Text ?? string.Empty).ToList();

    private static DeletedProfileEntry Gone(bool intact = true) =>
        new("old/20261205_120000", "old", "Old", new DateTime(2026, 12, 5, 12, 0, 0), "C:\\eeh-no-such-backups\\old", intact ? Print : null, intact, intact ? null : "the record is missing");

    // ===== 3. RUN: what executes when this file is used =====
    // The concept's rows: portrait, name, "Active" with the accent badge, or Switch; Delete is off on the active profile with the concept's reason.
    [AvaloniaFact]
    public void TheProfileListShowsTheActiveBadgeAndDeleteIsOffOnTheActiveProfile()
    {
        SavesScreen screen = Open();
        List<string> texts = Texts(Named<StackPanel>(screen, "ProfileList"));
        Assert.Contains("Main", texts);
        Assert.Contains("Second", texts);
        Assert.Contains("Mods and settings of its own", texts);
        Border badge = Named<StackPanel>(screen, "ProfileList").GetLogicalDescendants().OfType<Border>().Single(border => border.Classes.Contains("badge"));
        Assert.Contains("accent", badge.Classes);
        Assert.Equal(2, Named<StackPanel>(screen, "ProfileList").GetLogicalDescendants().OfType<Border>().Count(border => border.Classes.Contains("portrait")));
        Button deleteMain = ButtonNamed(screen, "Delete Main: switch to another profile first");
        Assert.False(deleteMain.IsEnabled);
        Assert.Equal("Switch to another profile first", ToolTip.GetTip(deleteMain));
        Assert.True(ToolTip.GetShowOnDisabled(deleteMain));
        Assert.Equal("Switch to another profile first", AutomationProperties.GetHelpText(deleteMain));
        Assert.True(ButtonNamed(screen, "Delete Second").IsEnabled);
        Assert.True(ButtonNamed(screen, "Switch to Second").IsEnabled);
        Assert.DoesNotContain(screen.GetLogicalDescendants().OfType<Button>(), button => AutomationProperties.GetName(button) == "Switch to Main");
        Assert.False(Named<StackPanel>(screen, "DeletedSection").IsVisible);
        Assert.Equal("Main", screen.ActiveProfile?.Name);
    }

    // Even when no profile is active (a broken active.json), the only profile cannot be deleted.
    [AvaloniaFact]
    public void TheLastProfileCannotBeDeleted()
    {
        SavesScreen screen = Open(profiles: [Second]);
        Button delete = ButtonNamed(screen, "Delete Second");
        Assert.False(delete.IsEnabled);
        Assert.Equal(SavesProfilesWording.LastProfileHelp, AutomationProperties.GetHelpText(delete));
    }

    // The portrait is the profile's place in the list modulo the three heroes (the concept's heroOf).
    [AvaloniaFact]
    public void APortraitIsThePlaceInTheListModuloTheThreeHeroes()
    {
        ProfileEntry third = Second with { Id = "p3", Name = "Third" };
        ProfileEntry fourth = Second with { Id = "p4", Name = "Fourth" };
        IReadOnlyList<ProfileEntry> all = [Main, Second, third, fourth];
        Assert.Equal([0, 1, 2, 0], all.Select(profile => SavesProfilesSection.PortraitIndex(all, profile.Id)).ToArray());
    }

    // Delete asks the rust sheet first (nothing runs on Cancel), then deletes by id with the plain result and the concept's toast.
    [AvaloniaFact]
    public void DeleteAsksFirstAndRunsOnlyWhenConfirmed()
    {
        SavesScreen screen = Open();
        var asked = new List<(string Title, string Body, string Label, bool Destructive)>();
        var toasts = new List<string>();
        screen.ToastAction = toasts.Add;
        screen.ConfirmAction = (title, body, label, destructive) =>
        {
            asked.Add((title, body, label, destructive));
            return Task.FromResult(false);
        };
        GameFilesScreenTests.Wait(screen.DeleteAsync(ButtonNamed(screen, "Delete Second"), Second));
        Assert.Equal(("Delete Second?", SavesProfilesWording.DeleteBody, "Delete profile", true), asked[0]);
        Assert.False(Named<TextBlock>(screen, "ProfileStatus").IsVisible);
        string? deletedId = null;
        screen.ConfirmAction = (_, _, _, _) => Task.FromResult(true);
        screen.DeleteProfileAction = (id, _) =>
        {
            deletedId = id;
            return ActionResult.Success(new Dictionary<string, object?> { [ProfilesActions.DeletedKey] = Gone() with { Name = "Second", ProfileId = "p2" } });
        };
        GameFilesScreenTests.Wait(screen.DeleteAsync(ButtonNamed(screen, "Delete Second"), Second));
        Assert.Equal("p2", deletedId);
        Assert.Equal("Second was deleted. Its final backup was checked and is kept under Deleted profiles.", Named<TextBlock>(screen, "ProfileStatus").Text);
        Assert.Equal(["Second deleted. Final backup kept."], toasts);
    }

    // The Deleted profiles list: Restore (no sheet) and Remove for good (its own sheet, which says it cannot be undone); a damaged backup cannot be restored.
    [AvaloniaFact]
    public void DeletedProfilesCanBeRestoredOrRemovedForGoodAfterTheirOwnSheet()
    {
        SavesScreen screen = Open(deleted: [Gone(), Gone(intact: false) with { Backup = "bad/1", ProfileId = "bad", Name = "Broken" }]);
        Assert.True(Named<StackPanel>(screen, "DeletedSection").IsVisible);
        Assert.Contains("Deleted " + At1200 + ". Final backup kept.", Texts(Named<StackPanel>(screen, "DeletedList")));
        Button restoreBroken = ButtonNamed(screen, "Restore Broken");
        Assert.False(restoreBroken.IsEnabled);
        Assert.Equal(SavesProfilesWording.DamagedHelp, AutomationProperties.GetHelpText(restoreBroken));
        string? restored = null;
        screen.RestoreDeletedAction = (backup, _) =>
        {
            restored = backup;
            return ProfileResult(new ProfileEntry("old", "Old", Made, false, true, 0));
        };
        var toasts = new List<string>();
        screen.ToastAction = toasts.Add;
        GameFilesScreenTests.Wait(screen.RestoreDeletedAsync(ButtonNamed(screen, "Restore Old"), Gone()));
        Assert.Equal("old/20261205_120000", restored);
        var asked = new List<(string Title, string Body, string Label, bool Destructive)>();
        screen.ConfirmAction = (title, body, label, destructive) =>
        {
            asked.Add((title, body, label, destructive));
            return Task.FromResult(false);
        };
        GameFilesScreenTests.Wait(screen.PurgeAsync(ButtonNamed(screen, "Remove for good: the backup of Old"), Gone()));
        Assert.Equal("Remove the backup of Old for good?", asked[0].Title);
        Assert.Contains("It cannot be undone.", asked[0].Body);
        Assert.True(asked[0].Destructive);
        screen.ConfirmAction = (_, _, _, _) => Task.FromResult(true);
        screen.PurgeAction = (backup, _) => ActionResult.Success(new Dictionary<string, object?> { [ProfilesActions.PurgedKey] = backup });
        GameFilesScreenTests.Wait(screen.PurgeAsync(ButtonNamed(screen, "Remove for good: the backup of Old"), Gone()));
        Assert.Equal(["Old restored", "Backup of Old removed"], toasts);
        Assert.Equal("The kept backup of Old was removed for good.", Named<TextBlock>(screen, "ProfileStatus").Text);
    }

    // Rename and Duplicate ask a name (Duplicate starts from the core's "<name> (2)"); Cancel runs nothing; the name reaches the action.
    [AvaloniaFact]
    public void RenameAndDuplicateAskANameFirst()
    {
        SavesScreen screen = Open();
        var asked = new List<(string Title, string Initial, int Maximum)>();
        screen.AskNameAction = (title, _, _, _, initial, maximum) =>
        {
            asked.Add((title, initial, maximum));
            return Task.FromResult<string?>(null);
        };
        GameFilesScreenTests.Wait(screen.DuplicateAsync(ButtonNamed(screen, "Duplicate Second"), Second));
        Assert.Equal(("Duplicate Second", "Second (2)", ProfilesActions.MaximumNameLength), asked[0]);
        (string Id, string Name)? renamed = null;
        screen.AskNameAction = (_, _, _, _, _, _) => Task.FromResult<string?>("Speedrun");
        screen.RenameProfileAction = (id, name, _) =>
        {
            renamed = (id, name);
            return ProfileResult(Second with { Name = name });
        };
        var toasts = new List<string>();
        screen.ToastAction = toasts.Add;
        GameFilesScreenTests.Wait(screen.RenameAsync(ButtonNamed(screen, "Rename Second"), Second));
        Assert.Equal(("p2", "Speedrun"), renamed);
        Assert.Equal(["Renamed to Speedrun"], toasts);
    }

    // Switch has no sheet (as in the concept); the line names the profile left; Home follows through SavesChanged.
    [AvaloniaFact]
    public void SwitchRunsWithoutASheetAndTellsTheStage()
    {
        SavesScreen screen = Open();
        int changes = 0;
        screen.SavesChanged += (_, _) => changes++;
        screen.SwitchProfileAction = (id, _) => ProfileResult(Second with { Active = true });
        GameFilesScreenTests.Wait(screen.SwitchAsync(ButtonNamed(screen, "Switch to Second"), Second));
        Assert.Equal("Switched to Second. The save of Main is kept in its profile, and a backup of it was made first.", Named<TextBlock>(screen, "ProfileStatus").Text);
        Assert.True(changes >= 1);
    }

    // Back up now: the step shows, every Saves button is off and the trigger is Busy; then the result; a progress line arriving late never overwrites it.
    [AvaloniaFact]
    public void BackUpShowsItsStepWithEveryButtonOffThenTheResult()
    {
        SavesScreen screen = Open();
        using var reported = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        IProgress<ProgressLine>? kept = null;
        screen.BackUpAction = progress =>
        {
            kept = progress;
            progress.Report(new ProgressLine(SavesActions.CheckingBackupStep, 1, 2));
            reported.Set();
            release.Wait(TimeSpan.FromSeconds(10));
            return Operation(SaveOperation.SaveBackup, Manual, "20261101_000000");
        };
        var toasts = new List<string>();
        screen.ToastAction = toasts.Add;
        Button trigger = Named<Button>(screen, "BackUpButton");
        Task running = screen.BackUpAsync(trigger);
        Assert.True(reported.Wait(TimeSpan.FromSeconds(10)));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Checking the backup against its record", Named<TextBlock>(screen, "SaveStatus").Text);
        Assert.True(screen.IsRunning);
        Assert.Equal("Busy", AutomationProperties.GetItemStatus(trigger));
        Assert.All(screen.GetLogicalDescendants().OfType<Button>(), button => Assert.False(button.IsEnabled, $"{AutomationProperties.GetName(button)} is on while an operation runs"));
        release.Set();
        GameFilesScreenTests.Wait(running);
        kept!.Report(new ProgressLine(SavesActions.WritingSaveStep, 2, 2));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Save backed up and checked as the backup from " + At1830 + ". The oldest backup was removed (backups to keep).", Named<TextBlock>(screen, "SaveStatus").Text);
        Assert.Equal(["Save backed up"], toasts);
        Assert.True(trigger.IsEnabled);
        Assert.False(screen.IsRunning);
    }

    // GAME_RUNNING is shown as the core words it, with no toast; a second operation started meanwhile does nothing.
    [AvaloniaFact]
    public void GameRunningIsShownPlainlyAndOnlyOneOperationRunsAtATime()
    {
        SavesScreen screen = Open();
        using var release = new ManualResetEventSlim();
        int calls = 0;
        screen.BackUpAction = _ =>
        {
            Interlocked.Increment(ref calls);
            release.Wait(TimeSpan.FromSeconds(10));
            return ActionResult.Failure(ErrorCode.GameRunning, "Close the game first: epic.exe is running. The save was not touched.");
        };
        var toasts = new List<string>();
        screen.ToastAction = toasts.Add;
        Task first = screen.BackUpAsync(Named<Button>(screen, "BackUpButton"));
        Task second = screen.BackUpAsync(Named<Button>(screen, "BackUpButton"));
        Assert.True(second.IsCompleted);
        release.Set();
        GameFilesScreenTests.Wait(first);
        Assert.Equal(1, calls);
        Assert.Equal("Close the game first: epic.exe is running. The save was not touched.", Named<TextBlock>(screen, "SaveStatus").Text);
        Assert.Empty(toasts);
    }

    [AvaloniaFact]
    public void AnExceptionInsideAnActionIsShownAsStopped()
    {
        SavesScreen screen = Open();
        screen.CreateProfileAction = _ => throw new InvalidOperationException("boom");
        GameFilesScreenTests.Wait(screen.CreateAsync(screen.ProfilesSection.NewProfile));
        Assert.Equal("The operation stopped: boom", Named<TextBlock>(screen, "ProfileStatus").Text);
        Assert.False(screen.IsRunning);
    }

    // Reset asks the rust sheet; Restore asks the teal one and restores by backup id; both write their own status line.
    [AvaloniaFact]
    public void ResetAndRestoreAskFirst()
    {
        SavesScreen screen = Open();
        var asked = new List<(string Title, string Label, bool Destructive)>();
        screen.ConfirmAction = (title, _, label, destructive) =>
        {
            asked.Add((title, label, destructive));
            return Task.FromResult(false);
        };
        GameFilesScreenTests.Wait(screen.ResetAsync(Named<Button>(screen, "ResetButton")));
        GameFilesScreenTests.Wait(screen.RestoreAsync(ButtonNamed(screen, "Restore the backup from " + At1830 + ""), Manual));
        Assert.Equal([("Reset this profile's save?", "Reset save", true), ("Restore this backup?", "Restore", false)], asked);
        Assert.Equal("Your current save is backed up first, then replaced by the backup from " + At1830 + ".", SavesBackupsWording.RestoreBody(Manual));
        string? source = null;
        screen.ConfirmAction = (_, _, _, _) => Task.FromResult(true);
        screen.RestoreAction = (id, _) =>
        {
            source = id;
            return Operation(SaveOperation.SaveRestore, Manual with { Id = "20261206_190000", Created = BackupTime.AddMinutes(30) });
        };
        GameFilesScreenTests.Wait(screen.RestoreAsync(ButtonNamed(screen, "Restore the backup from " + At1830 + ""), Manual));
        Assert.Equal("20261206_183005", source);
        Assert.Equal("The backup from " + At1830 + " is the save now, checked. The save before it is the backup from " + At1900 + ".", Named<TextBlock>(screen, "SaveStatus").Text);
        screen.ResetAction = _ => Operation(SaveOperation.SaveReset, Manual);
        GameFilesScreenTests.Wait(screen.ResetAsync(Named<Button>(screen, "ResetButton")));
        Assert.StartsWith("Save reset: the game will start like a first launch.", Named<TextBlock>(screen, "SaveStatus").Text);
    }

    // No backups yet: the concept's empty row; a damaged backup cannot be restored and says why.
    [AvaloniaFact]
    public void TheBackupsListShowsTheEmptyRowAndRefusesADamagedBackup()
    {
        SavesScreen empty = Open(backups: []);
        Assert.Contains(SavesBackupsWording.NoBackupsTitle, Texts(Named<StackPanel>(empty, "BackupList")));
        SavesScreen damaged = Open(backups: [Manual with { Intact = false, Problem = "the registry lines differ from its record" }]);
        Button restore = ButtonNamed(damaged, "Restore the backup from " + At1830 + "");
        Assert.False(restore.IsEnabled);
        Assert.Equal(SavesBackupsWording.DamagedHelp, AutomationProperties.GetHelpText(restore));
    }

    // A leftover sentinel: the note with Keep current and Restore backup (never silent); Keep current sends the choice, the note goes away and the result stays in the save section's status line.
    [AvaloniaFact]
    public void TheRecoveryNoteOffersKeepCurrentAndRestoreBackup()
    {
        var pending = new RecoveryReport(true, false, null, Manual, null);
        SavesScreen screen = Open(report: pending);
        Assert.True(Named<Border>(screen, "RecoveryNote").IsVisible);
        Assert.Equal(SavesWording.PendingTitle, Named<TextBlock>(screen, "RecoveryTitle").Text);
        Assert.True(Named<Button>(screen, "KeepButton").IsVisible);
        Assert.True(Named<Button>(screen, "RestoreBackupButton").IsVisible);
        Assert.True(screen.IsRecoveryPending);
        RecoveryChoice? chosen = null;
        screen.RecoverAction = (choice, _) =>
        {
            if (choice is not null)
            {
                chosen = choice;
            }
            return Report(chosen is null ? pending : new RecoveryReport(false, false, null, null, chosen));
        };
        GameFilesScreenTests.Wait(screen.RecoverAsync(Named<Button>(screen, "KeepButton"), RecoveryChoice.Keep));
        Assert.Equal(RecoveryChoice.Keep, chosen);
        Assert.False(Named<Border>(screen, "RecoveryNote").IsVisible);
        Assert.False(screen.IsRecoveryPending);
        Assert.True(Named<TextBlock>(screen, "SaveStatus").IsVisible);
        Assert.Equal("The current save is kept. The backup from before the session stays in Backups.", Named<TextBlock>(screen, "SaveStatus").Text);
    }

    // While the note waits, every write the core would refuse with RECOVERY_PENDING is off and says why; Back up now and Remove for good stay on; the
    // note reads text first, then its buttons, whose accessible names start with their visible words. After Keep current they are on again.
    [AvaloniaFact]
    public void WhileTheNoteWaitsTheWritesItBlocksAreOffAndSayWhy()
    {
        var pending = new RecoveryReport(true, false, null, Manual, null);
        SavesScreen screen = Open(deleted: [Gone()], report: pending);
        foreach (string name in new[] { "Switch to Second", "Rename Second", "Duplicate Second", "Delete Second", "Restore Old", "Restore the backup from " + At1830 })
        {
            Button blocked = ButtonNamed(screen, name);
            Assert.False(blocked.IsEnabled, name);
            Assert.Equal(SavesWording.WaitForNoteHelp, AutomationProperties.GetHelpText(blocked));
        }
        Assert.False(Named<Button>(screen, "NewProfileButton").IsEnabled);
        Assert.False(Named<Button>(screen, "ResetButton").IsEnabled);
        Assert.True(Named<Button>(screen, "BackUpButton").IsEnabled);
        Assert.True(ButtonNamed(screen, "Remove for good: the backup of Old").IsEnabled);
        Assert.Equal(SavesWording.KeepName, AutomationProperties.GetName(Named<Button>(screen, "KeepButton")));
        Assert.Equal(SavesWording.RestoreBackupName, AutomationProperties.GetName(Named<Button>(screen, "RestoreBackupButton")));
        Grid note = (Grid)Named<Border>(screen, "RecoveryNote").Child!;
        Assert.True(Grid.GetColumn(Named<StackPanel>(screen, "RecoveryButtons")) > Grid.GetColumn((Control)Named<TextBlock>(screen, "RecoveryTitle").Parent!));
        Assert.Equal(3, note.ColumnDefinitions.Count);
        bool kept = false;
        screen.RecoverAction = (choice, _) =>
        {
            kept |= choice == RecoveryChoice.Keep;
            return Report(kept ? new RecoveryReport(false, false, null, null, RecoveryChoice.Keep) : pending);
        };
        GameFilesScreenTests.Wait(screen.RecoverAsync(Named<Button>(screen, "KeepButton"), RecoveryChoice.Keep));
        Assert.True(ButtonNamed(screen, "Switch to Second").IsEnabled);
        Assert.Null(AutomationProperties.GetHelpText(ButtonNamed(screen, "Switch to Second")));
    }

    [AvaloniaFact]
    public void TheRecoveryNoteHidesRestoreBackupWhenItsBackupIsDamaged()
    {
        SavesScreen screen = Open(report: new RecoveryReport(true, false, null, Manual with { Intact = false, Problem = "the record is missing." }, null));
        Assert.True(Named<Button>(screen, "KeepButton").IsVisible);
        Assert.False(Named<Button>(screen, "RestoreBackupButton").IsVisible);
        Assert.Contains("(the record is missing)", Named<TextBlock>(screen, "RecoveryText").Text);
        SavesScreen busy = Open(report: new RecoveryReport(false, true, null, null, null));
        Assert.Equal(SavesWording.InProgressTitle, Named<TextBlock>(busy, "RecoveryTitle").Text);
        Assert.False(Named<StackPanel>(busy, "RecoveryButtons").IsVisible);
    }

    // The integrity rows: the concept's labels in the ledger's order, Passed or Failed; without a known install the row says to choose it.
    [AvaloniaFact]
    public void TheIntegrityRowsShowTheLatestResults()
    {
        SavesScreen screen = Open();
        Assert.Contains("Choose the game folder in Game files to see the latest results.", Texts(Named<StackPanel>(screen, "IntegrityList")));
        string? asked = null;
        screen.ReadIntegrityAction = folder =>
        {
            asked = folder;
            return ActionResult.Success(new Dictionary<string, object?>
            {
                [SavesActions.RowsKey] = new List<LedgerEntry>
                {
                    new("2026-12-06T10:00:00Z", "save.restart.persist_progress", true, [], "run-7", "windows", null),
                    new("2026-12-06T10:00:00Z", "save.kill", false, [], null, "windows", null),
                },
            });
        };
        screen.InstallFolder = "C:\\eeh-no-such-install";
        GameFilesScreenTests.Wait(screen.IntegrityLoading);
        List<string> texts = Texts(Named<StackPanel>(screen, "IntegrityList"));
        Assert.Equal("C:\\eeh-no-such-install", asked);
        Assert.Equal(["Restart keeps mission progress", "Test save.restart.persist_progress, run run-7", "Passed", "Save survives a forced kill", "Test save.kill", "Failed"], texts);
    }
}
