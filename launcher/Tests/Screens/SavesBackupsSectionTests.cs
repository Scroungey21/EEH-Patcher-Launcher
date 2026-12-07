// FILE: launcher/Tests/Screens/SavesBackupsSectionTests.cs
// WHAT: Headless tests of the Saves screen's save section with stubbed save actions (no save is ever touched): the backups note naming every moment a backup is made, Back up now's step with every button off then its result (late progress dropped), GAME_RUNNING shown as the core words it with one operation at a time, Reset and Restore asking first, and the Backups list's empty row and damaged backup.
// ROLE: Tests
// TALKS TO: launcher/Tests/Screens/SavesScreenTests.cs, launcher/App/Screens/SavesBackupsWording.cs, launcher/App/Screens/SavesScreen.axaml, launcher/App/Screens/SavesScreen.axaml.cs, launcher/Core/Actions/SavesActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Shapes/SaveOperation.cs, launcher/Tests/Screens/GameFilesScreenTests.cs
// EDIT HERE: Open, Named and the Manual backup come from launcher/Tests/Screens/SavesScreenTests.cs.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using EEH.Core.Actions;
using EEH.Core.Shapes;
using EEH.Launcher.Screens;
using Xunit;

namespace EEH.Tests;

public sealed class SavesBackupsSectionTests
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: SavesScreenTests.Open, SavesScreenTests.Named and the stubs come from launcher/Tests/Screens/SavesScreenTests.cs)

    // ===== 3. RUN: what executes when this file is used =====
    // The concept's note under "Save of this profile", with the moments Phase 3 and 4 added: launch (Play), reset, restore and profile switch.
    [AvaloniaFact]
    public void TheBackupsNoteNamesEveryMomentABackupIsMade()
    {
        SavesScreen screen = SavesScreenTests.Open();
        Assert.Equal("Backups are made before every launch, reset, restore and profile switch", SavesScreenTests.Named<TextBlock>(screen, "BackupsNote").Text);
    }

    // Back up now: the step shows, every Saves button is off and the trigger is Busy; then the result; a progress line arriving late never overwrites it.
    [AvaloniaFact]
    public void BackUpShowsItsStepWithEveryButtonOffThenTheResult()
    {
        SavesScreen screen = SavesScreenTests.Open();
        using var reported = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        IProgress<ProgressLine>? kept = null;
        screen.BackUpAction = progress =>
        {
            kept = progress;
            progress.Report(new ProgressLine(SavesActions.CheckingBackupStep, 1, 2));
            reported.Set();
            release.Wait(TimeSpan.FromSeconds(10));
            return SavesScreenTests.Operation(SaveOperation.SaveBackup, SavesScreenTests.Manual, "20261101_000000");
        };
        var toasts = new List<string>();
        screen.ToastAction = toasts.Add;
        Button trigger = SavesScreenTests.Named<Button>(screen, "BackUpButton");
        Task running = screen.BackUpAsync(trigger);
        Assert.True(reported.Wait(TimeSpan.FromSeconds(10)));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Checking the backup against its record", SavesScreenTests.Named<TextBlock>(screen, "SaveStatus").Text);
        Assert.True(screen.IsRunning);
        Assert.Equal("Busy", AutomationProperties.GetItemStatus(trigger));
        Assert.All(screen.GetLogicalDescendants().OfType<Button>(), button => Assert.False(button.IsEnabled, $"{AutomationProperties.GetName(button)} is on while an operation runs"));
        release.Set();
        GameFilesScreenTests.Wait(running);
        kept!.Report(new ProgressLine(SavesActions.WritingSaveStep, 2, 2));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Save backed up and checked as the backup from " + SavesScreenTests.At1830 + ". The oldest backup was removed (backups to keep).", SavesScreenTests.Named<TextBlock>(screen, "SaveStatus").Text);
        Assert.Equal(["Save backed up"], toasts);
        Assert.True(trigger.IsEnabled);
        Assert.False(screen.IsRunning);
    }

    // GAME_RUNNING is shown as the core words it, with no toast; a second operation started meanwhile does nothing.
    [AvaloniaFact]
    public void GameRunningIsShownPlainlyAndOnlyOneOperationRunsAtATime()
    {
        SavesScreen screen = SavesScreenTests.Open();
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
        Task first = screen.BackUpAsync(SavesScreenTests.Named<Button>(screen, "BackUpButton"));
        Task second = screen.BackUpAsync(SavesScreenTests.Named<Button>(screen, "BackUpButton"));
        Assert.True(second.IsCompleted);
        release.Set();
        GameFilesScreenTests.Wait(first);
        Assert.Equal(1, calls);
        Assert.Equal("Close the game first: epic.exe is running. The save was not touched.", SavesScreenTests.Named<TextBlock>(screen, "SaveStatus").Text);
        Assert.Empty(toasts);
    }

    // Reset asks the rust sheet; Restore asks the teal one and restores by backup id; both write their own status line.
    [AvaloniaFact]
    public void ResetAndRestoreAskFirst()
    {
        SavesScreen screen = SavesScreenTests.Open();
        var asked = new List<(string Title, string Label, bool Destructive)>();
        screen.ConfirmAction = (title, _, label, destructive) =>
        {
            asked.Add((title, label, destructive));
            return Task.FromResult(false);
        };
        GameFilesScreenTests.Wait(screen.ResetAsync(SavesScreenTests.Named<Button>(screen, "ResetButton")));
        GameFilesScreenTests.Wait(screen.RestoreAsync(SavesScreenTests.ButtonNamed(screen, "Restore the backup from " + SavesScreenTests.At1830 + ""), SavesScreenTests.Manual));
        Assert.Equal([("Reset this profile's save?", "Reset save", true), ("Restore this backup?", "Restore", false)], asked);
        Assert.Equal("Your current save is backed up first, then replaced by the backup from " + SavesScreenTests.At1830 + ".", SavesBackupsWording.RestoreBody(SavesScreenTests.Manual));
        string? source = null;
        screen.ConfirmAction = (_, _, _, _) => Task.FromResult(true);
        screen.RestoreAction = (id, _) =>
        {
            source = id;
            return SavesScreenTests.Operation(SaveOperation.SaveRestore, SavesScreenTests.Manual with { Id = "20261206_190000", Created = SavesScreenTests.BackupTime.AddMinutes(30) });
        };
        GameFilesScreenTests.Wait(screen.RestoreAsync(SavesScreenTests.ButtonNamed(screen, "Restore the backup from " + SavesScreenTests.At1830 + ""), SavesScreenTests.Manual));
        Assert.Equal("20261206_183005", source);
        Assert.Equal("The backup from " + SavesScreenTests.At1830 + " is the save now, checked. The save before it is the backup from " + SavesScreenTests.At1900 + ".", SavesScreenTests.Named<TextBlock>(screen, "SaveStatus").Text);
        screen.ResetAction = _ => SavesScreenTests.Operation(SaveOperation.SaveReset, SavesScreenTests.Manual);
        GameFilesScreenTests.Wait(screen.ResetAsync(SavesScreenTests.Named<Button>(screen, "ResetButton")));
        Assert.StartsWith("Save reset: the game will start like a first launch.", SavesScreenTests.Named<TextBlock>(screen, "SaveStatus").Text);
    }

    // No backups yet: the concept's empty row; a damaged backup cannot be restored and says why.
    [AvaloniaFact]
    public void TheBackupsListShowsTheEmptyRowAndRefusesADamagedBackup()
    {
        SavesScreen empty = SavesScreenTests.Open(backups: []);
        Assert.Contains(SavesBackupsWording.NoBackupsTitle, SavesScreenTests.Texts(SavesScreenTests.Named<StackPanel>(empty, "BackupList")));
        SavesScreen damaged = SavesScreenTests.Open(backups: [SavesScreenTests.Manual with { Intact = false, Problem = "the registry lines differ from its record" }]);
        Button restore = SavesScreenTests.ButtonNamed(damaged, "Restore the backup from " + SavesScreenTests.At1830 + "");
        Assert.False(restore.IsEnabled);
        Assert.Equal(SavesBackupsWording.DamagedHelp, AutomationProperties.GetHelpText(restore));
    }
}
