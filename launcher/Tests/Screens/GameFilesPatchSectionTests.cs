// FILE: launcher/Tests/Screens/GameFilesPatchSectionTests.cs
// WHAT: Headless tests of the Game files patch section with stubbed actions (no game folder is ever touched): which buttons each state offers, Verify's steps and verdict, Remove patch and Roll back asking the sheet first (nothing runs on Cancel), the toasts, the Roll back list (newest first, deploy backups included, the files in place not offered), GAME_RUNNING shown plainly, everything off while an operation or Check files runs, late progress never overwriting the result, the interrupted operation said once (the note only labels its buttons), the status line hidden while empty, the seconds shown while an operation runs, a roll back's backup titled with its own time and its target on its own line, the help text of the roll back that would change nothing, the row of a backup whose record cannot be read, and (Phase 6) Remove patch passing the sheet's "Also revert all mods first" switch on.
// ROLE: Tests
// TALKS TO: launcher/App/Screens/GameFilesPatchSection.axaml, launcher/App/Screens/GameFilesPatchSection.axaml.cs, launcher/App/Screens/GameFilesScreen.axaml, launcher/App/Screens/GameFilesScreen.axaml.cs, launcher/Tests/Screens/GameFilesScreenTests.cs, launcher/Core/Actions/PatchActions.cs, launcher/Core/Actions/BackupActions.cs, launcher/Core/Actions/InstallActions.cs, launcher/Core/Rules/PatchStateRules.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/Install.cs, launcher/Core/Shapes/InstallSource.cs, launcher/Core/Shapes/PatchEvidence.cs, launcher/Core/Shapes/PatchStatus.cs, launcher/Core/Shapes/BackupEntry.cs, launcher/Core/Shapes/BackupFile.cs, launcher/Core/Shapes/BackupKind.cs, launcher/Core/Shapes/PatchJournal.cs, launcher/Core/Shapes/PatchOperation.cs, launcher/Core/Shapes/PatchOperationResult.cs, launcher/Core/Shapes/PatchCounts.cs, launcher/Core/Shapes/PatchOutcome.cs, launcher/Core/Shapes/PatchState.cs, launcher/Core/Shapes/FileChange.cs, launcher/Core/Shapes/VerifyResult.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/App/Screens/GameFilesPatchWording.cs
// EDIT HERE: the install folder is one that does not exist (C:\eeh-no-such-install), and GameFilesScreenTests.Open stubs every action to fail the test when called; a test opts in to the ones it needs.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using EEH.Core.Actions;
using EEH.Core.Rules;
using EEH.Core.Shapes;
using EEH.Launcher.Screens;
using Xunit;

namespace EEH.Tests;

public sealed class GameFilesPatchSectionTests
{
    private const string Folder = "C:\\eeh-no-such-install";
    private const string Live = "7DEA6F83B04B54EB65CA92E80D67BA65444B22EDA580584596F95BC01DBC04CC";
    private const string Original = "B1FE16AB7CD4E50645F21EAC5E01959625D7B4AE07B2433C250B3669CF5DE3B2";
    private const string Helper = "C445E6ED772199D7C0B6B98909D57B9F4E61FFA2E14CF24A25154FAA4C18A235";
    private static readonly DateTime Removal = new(2026, 12, 6, 17, 5, 56);
    private static readonly DateTime Deploy = new(2026, 12, 5, 19, 38, 35);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    private static (GameFilesScreen Screen, GameFilesPatchSection Section) Open(ActionResult inspection, params BackupEntry[] backups)
    {
        var (_, screen) = GameFilesScreenTests.Open(null);
        GameFilesPatchSection section = screen.PatchSection;
        section.ListBackupsAction = _ => ActionResult.Success(new Dictionary<string, object?> { [BackupActions.BackupsKey] = backups });
        screen.Show(inspection);
        GameFilesScreenTests.Wait(section.BackupsLoading);
        return (screen, section);
    }

    private static ActionResult State(PatchState state = PatchState.PatchedVerified, string? original = Original, string? helper = Helper, PatchJournal? interrupted = null) =>
        GameFilesScreenTests.Inspection(state: state, folder: Folder, original: original, helper: helper, interrupted: interrupted);

    private static T Named<T>(GameFilesPatchSection section, string name) where T : Control =>
        section.FindControl<T>(name) ?? throw new Xunit.Sdk.XunitException($"the patch section has no {typeof(T).Name} named {name}");

    private static string Status(GameFilesPatchSection section) => Named<TextBlock>(section, "OperationStatus").Text ?? string.Empty;

    private static BackupEntry Backup(string id, BackupKind kind, DateTime created, PatchOperation reason, string? assembly, string? helper, PatchState state) =>
        new(id, kind, created, reason, null, "C:\\eeh-no-such-backups\\" + id,
            [new BackupFile("Assembly-CSharp.dll", assembly is not null, 1, assembly), new BackupFile("EEHOffline.dll", helper is not null, 1, helper)], state);

    private static List<Button> RowButtons(GameFilesPatchSection section) => Named<StackPanel>(section, "BackupList").GetLogicalDescendants().OfType<Button>().ToList();

    private static ActionResult Operation(PatchOperation kind, BackupEntry? backup, bool changed = true) =>
        ActionResult.Success(new Dictionary<string, object?> { [PatchActions.OperationKey] = new PatchOperationResult(kind, changed, backup, [new FileChange("Assembly-CSharp.dll", Live, Original)], null) });

    private static VerifyResult Verdict(string? live, string? helperLive, int failed = 0) =>
        new(Original, "D57A", Live, live, live == Live, Helper, helperLive, helperLive == Helper, true, true, new PatchCounts(82, 81 - failed, 1, failed),
            failed > 0 ? [new PatchOutcome("Patch_Shop_Buy", "failed", "boom")] : [], null, 12.3);

    // ===== 3. RUN: what executes when this file is used =====
    [AvaloniaFact]
    public void EachStateOffersOnlyTheButtonsThatCanDoSomething()
    {
        var (_, verified) = Open(State());
        Assert.True(Named<Button>(verified, "VerifyButton").IsEnabled);
        Assert.False(Named<Button>(verified, "RepairButton").IsEnabled);
        Assert.True(Named<Button>(verified, "RemovePatchButton").IsEnabled);
        var (_, removed) = Open(State(PatchState.Original, helper: null));
        Assert.True(Named<Button>(removed, "RepairButton").IsEnabled);
        Assert.False(Named<Button>(removed, "RemovePatchButton").IsEnabled);
        var (_, plain) = Open(State(PatchState.Modified, original: null));
        Assert.False(Named<Button>(plain, "VerifyButton").IsEnabled);
        Assert.False(Named<Button>(plain, "RepairButton").IsEnabled);
        Assert.False(Named<Button>(plain, "RemovePatchButton").IsEnabled);
    }

    // The stub reports the first step and waits: the step is shown and every button (and Check files, Change) is off; then the verdict and a refresh request.
    [AvaloniaFact]
    public void VerifyShowsItsStepsThenTheVerdictAndAsksTheStageToReRead()
    {
        var (screen, section) = Open(State());
        using var reported = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        string? changed = null;
        screen.PatchChanged += (_, folder) => changed = folder;
        section.VerifyAction = (folder, progress) =>
        {
            progress.Report(new ProgressLine(PatchActions.PatchingStep, 0, 1));
            reported.Set();
            release.Wait(TimeSpan.FromSeconds(10));
            return ActionResult.Success(new Dictionary<string, object?> { [PatchActions.VerifyKey] = Verdict(Live, Helper) });
        };
        Task running = section.VerifyAsync();
        Assert.True(reported.Wait(TimeSpan.FromSeconds(10)));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Rebuilding the patch from the original DLL", Status(section));
        Assert.True(section.IsRunning);
        foreach (string name in new[] { "VerifyButton", "RepairButton", "RemovePatchButton" })
        {
            Assert.False(Named<Button>(section, name).IsEnabled);
        }
        Assert.False(screen.FindControl<Button>("CheckButton")!.IsEnabled);
        Assert.False(screen.FindControl<Button>("ChangeButton")!.IsEnabled);
        release.Set();
        GameFilesScreenTests.Wait(running);
        Assert.Equal("Verified: identical to a fresh patch", Status(section));
        Assert.Equal(Folder, changed);
        Assert.True(Named<Button>(section, "VerifyButton").IsEnabled);
        Assert.True(screen.FindControl<Button>("CheckButton")!.IsEnabled);
    }

    [AvaloniaFact]
    public void TheVerdictNamesWhatDiffers()
    {
        Assert.Equal("Not verified. Assembly-CSharp.dll is the original game DLL: the patch is not applied. EEHOffline.dll is missing. Repair puts the fresh patch in place.",
            GameFilesPatchWording.VerifySentence(Verdict(Original, null)));
        Assert.Equal("Not verified. Assembly-CSharp.dll (0000000000000000) differs from a fresh patch (7dea6f83b04b54eb). Repair puts the fresh patch in place.",
            GameFilesPatchWording.VerifySentence(Verdict(new string('0', 64), Helper)));
        Assert.StartsWith("Not verified. 1 patch failed (Patch_Shop_Buy).", GameFilesPatchWording.VerifySentence(Verdict(Live, Helper, failed: 1)));
    }

    // Remove patch asks the sheet first (rust confirm); Cancel runs nothing (the action stub would fail the test); confirm runs it and shows the toast.
    [AvaloniaFact]
    public void RemovePatchAsksFirstAndRunsOnlyWhenConfirmed()
    {
        var (_, section) = Open(State());
        var asked = new List<(string Title, string Body, string Label, bool Destructive)>();
        var toasts = new List<string>();
        section.ToastAction = toasts.Add;
        section.ConfirmAction = (title, body, label, destructive) =>
        {
            asked.Add((title, body, label, destructive));
            return Task.FromResult(false);
        };
        GameFilesScreenTests.Wait(section.RemovePatchAsync());
        Assert.Equal(("Remove the offline patch?", "Remove patch", true), (asked[0].Title, asked[0].Label, asked[0].Destructive));
        Assert.StartsWith("The original game DLL is put back and the helper removed.", asked[0].Body);
        Assert.Equal(string.Empty, Status(section));
        Assert.False(Named<TextBlock>(section, "OperationStatus").IsVisible);
        BackupEntry made = Backup("20261206_170556", BackupKind.Launcher, Removal, PatchOperation.RemovePatch, Live, Helper, PatchState.PatchedVerified);
        section.ConfirmAction = (_, _, _, _) => Task.FromResult(true);
        section.RemovePatchAction = (folder, _, _) => Operation(PatchOperation.RemovePatch, made);
        GameFilesScreenTests.Wait(section.RemovePatchAsync());
        Assert.Equal("Patch removed. The replaced files are kept as the newest backup.", Status(section));
        Assert.True(Named<TextBlock>(section, "OperationStatus").IsVisible);
        Assert.Equal(["Patch removed"], toasts);
    }

    // Phase 6: while mods own game files, Remove patch's sheet carries "Also revert all mods first" (on); the switch's answer goes to remove-patch.
    [AvaloniaFact]
    public void RemovePatchPassesTheRevertModsSwitchOn()
    {
        var (_, section) = Open(State());
        section.ModsApplied = true;
        var asked = new List<(string Option, bool On)>();
        bool answer = true;
        section.ConfirmWithOptionAction = (_, _, _, _, option, on) =>
        {
            asked.Add((option, on));
            return Task.FromResult((true, answer));
        };
        var reverts = new List<bool>();
        section.RemovePatchAction = (_, revert, _) =>
        {
            reverts.Add(revert);
            return Operation(PatchOperation.RemovePatch, null);
        };
        GameFilesScreenTests.Wait(section.RemovePatchAsync());
        answer = false;
        GameFilesScreenTests.Wait(section.RemovePatchAsync());
        Assert.Equal([(GameFilesPatchWording.RevertModsOption, true), (GameFilesPatchWording.RevertModsOption, true)], asked);
        Assert.Equal([true, false], reverts);
        Assert.Equal("Also revert all mods first", GameFilesPatchWording.RevertModsOption);
    }

    // The list is shown in the action's order (newest first) with the deploy backups; the backup equal to the files in place is not offered.
    [AvaloniaFact]
    public void RollBackListsEveryBackupAndAsksBeforeRollingBack()
    {
        BackupEntry removal = Backup("20261206_170556", BackupKind.Launcher, Removal, PatchOperation.RemovePatch, Live, Helper, PatchState.PatchedVerified);
        BackupEntry deploy = Backup("live_20261205_193835", BackupKind.Deploy, Deploy, PatchOperation.Deploy, Original, null, PatchState.Original);
        var (_, section) = Open(State(), removal, deploy);
        List<Button> buttons = RowButtons(section);
        Assert.Equal(2, buttons.Count);
        Assert.Equal("Roll back to Before removing the patch, 2026-12-06 17:05:56", Avalonia.Automation.AutomationProperties.GetName(buttons[0]));
        Assert.Equal("Roll back to Deploy of 2026-12-05 19:38:35", Avalonia.Automation.AutomationProperties.GetName(buttons[1]));
        Assert.False(buttons[0].IsEnabled);
        Assert.Equal("These are the files in place now.", Avalonia.Automation.AutomationProperties.GetHelpText(buttons[0]));
        Assert.True(buttons[1].IsEnabled);
        Assert.True(string.IsNullOrEmpty(Avalonia.Automation.AutomationProperties.GetHelpText(buttons[1])));
        Assert.Equal("Not applied   Assembly-CSharp b1fe16ab7cd4e506   EEHOffline absent", GameFilesPatchWording.BackupLine(deploy));
        string? body = null;
        string? rolledTo = null;
        var toasts = new List<string>();
        section.ToastAction = toasts.Add;
        section.ConfirmAction = (_, text, label, destructive) =>
        {
            body = text;
            return Task.FromResult(destructive && label == "Roll back");
        };
        section.RollbackAction = (_, id, _) =>
        {
            rolledTo = id;
            return Operation(PatchOperation.Rollback, Backup("20261206_171000", BackupKind.Launcher, Removal.AddMinutes(4), PatchOperation.Rollback, Live, Helper, PatchState.PatchedVerified) with { RolledBackTo = id });
        };
        buttons[1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        DateTime limit = DateTime.UtcNow.AddSeconds(10);
        while (toasts.Count == 0 && DateTime.UtcNow < limit)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(5);
        }
        Assert.Equal("The game DLLs go back to the ones saved in \"Deploy of 2026-12-05 19:38:35\". Saves are not touched. You can roll forward again from this list.", body);
        Assert.Equal("live_20261205_193835", rolledTo);
        Assert.Equal(["Rolled back and checked"], toasts);
        Assert.Equal("Rolled back and checked byte for byte. The replaced files are kept as the newest backup.", Status(section));
    }

    // The stage's refresh disables Remove patch after it ran; the keyboard focus moves to Verify instead of being lost.
    [AvaloniaFact]
    public void FocusLandsOnVerifyWhenTheRefreshDisablesTheButtonThatRan()
    {
        var (screen, section) = Open(State());
        Button remove = Named<Button>(section, "RemovePatchButton");
        remove.Focus(Avalonia.Input.NavigationMethod.Tab);
        section.ConfirmAction = (_, _, _, _) => Task.FromResult(true);
        section.RemovePatchAction = (_, _, _) => Operation(PatchOperation.RemovePatch, null);
        screen.PatchChanged += (_, _) => screen.Show(State(PatchState.Original, helper: null));
        GameFilesScreenTests.Wait(section.RemovePatchAsync());
        GameFilesScreenTests.Wait(section.BackupsLoading);
        Assert.False(remove.IsEnabled);
        Assert.Same(Named<Button>(section, "VerifyButton"), TopLevel.GetTopLevel(section)!.FocusManager!.GetFocusedElement());
    }

    [AvaloniaFact]
    public void GameRunningIsShownPlainlyAndNothingElseHappens()
    {
        var (_, section) = Open(State(PatchState.Original, helper: null));
        var toasts = new List<string>();
        section.ToastAction = toasts.Add;
        section.RepairAction = (_, _) => ActionResult.Failure(ErrorCode.GameRunning, $"Close the game first: epic.exe is running from {Folder}. Nothing was changed.");
        GameFilesScreenTests.Wait(section.RepairAsync(Named<Button>(section, "RepairButton")));
        Assert.Equal($"Close the game first: epic.exe is running from {Folder}. Nothing was changed.", Status(section));
        Assert.Empty(toasts);
        Assert.True(Named<Button>(section, "RepairButton").IsEnabled);
    }

    // Progress<T> posts its lines; one that arrives after the result must not replace it.
    [AvaloniaFact]
    public void ALateProgressLineNeverOverwritesTheResult()
    {
        var (_, section) = Open(State(PatchState.Original, helper: null));
        section.RepairAction = (_, progress) =>
        {
            progress.Report(new ProgressLine(PatchActions.WritingStep, 2, 2));
            progress.Report(new ProgressLine(PatchActions.VerifyingStep, 2, 2));
            return Operation(PatchOperation.Repair, null, changed: false);
        };
        GameFilesScreenTests.Wait(section.RepairAsync(Named<Button>(section, "RepairButton")));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Nothing to repair: the game files already equal a fresh patch of the original.", Status(section));
    }

    [AvaloniaFact]
    public void CheckFilesBlocksThePatchButtons()
    {
        var (screen, section) = Open(State());
        using var release = new ManualResetEventSlim();
        screen.CheckFilesAction = (_, _, _) =>
        {
            release.Wait(TimeSpan.FromSeconds(10));
            return ActionResult.Failure(ErrorCode.Cancelled, "stopped");
        };
        Task checking = screen.CheckFilesAsync();
        Dispatcher.UIThread.RunJobs();
        Assert.False(Named<Button>(section, "VerifyButton").IsEnabled);
        Assert.False(Named<Button>(section, "RemovePatchButton").IsEnabled);
        release.Set();
        GameFilesScreenTests.Wait(checking);
        Assert.True(Named<Button>(section, "VerifyButton").IsEnabled);
    }

    // The status comes from the real rules (UTC times): when the operation started and what it left are said once, in the patch reason; the note only
    // labels its two buttons.
    [AvaloniaFact]
    public void AnInterruptedOperationIsDescribedOnceAndTheNoteOffersTheWayOut()
    {
        var journal = new PatchJournal(PatchOperation.Repair, Folder, "20261206_170556", "writing", new DateTimeOffset(2026, 12, 6, 16, 5, 0, TimeSpan.Zero), 4242, []);
        var evidence = new PatchEvidence(Live, Original, Helper, null, null, [Live], Journal: journal);
        PatchStatus status = PatchStateRules.Decide(evidence, null, TimeZoneInfo.Utc);
        var install = new Install(Folder, InstallSource.Argument, "4.6.3f1", 32, null);
        var (_, section) = Open(ActionResult.Success(new Dictionary<string, object?> { [InstallActions.InstallKey] = install, [PatchActions.PatchKey] = status }));
        string reason = Named<TextBlock>(section, "PatchReason").Text ?? string.Empty;
        string note = Named<TextBlock>(section, "InterruptedText").Text ?? string.Empty;

        Assert.True(Named<Border>(section, "InterruptedNote").IsVisible);
        Assert.Contains("An earlier repair did not finish (started 2026-12-06 16:05)", reason);
        Assert.Equal(1, (reason + " " + note).Split("did not finish").Length - 1);
        Assert.Equal(GameFilesPatchWording.InterruptedLabel, note);
        Assert.Equal("Roll back to the backup 20261206_170556 of the repair that did not finish",
            Avalonia.Automation.AutomationProperties.GetName(Named<Button>(section, "InterruptedRollBackButton")));
        Assert.True(Named<Button>(section, "InterruptedRollBackButton").IsEnabled);
        Assert.True(Named<Button>(section, "InterruptedRepairButton").IsEnabled);
        Assert.True(Named<Button>(section, "RepairButton").IsEnabled);
    }

    // A roll back's backup is titled with its own time only; where it rolled back to is the line under it.
    [AvaloniaFact]
    public void ARollBacksBackupNamesItsTargetOnItsOwnLine()
    {
        BackupEntry deploy = Backup("live_20261205_193835", BackupKind.Deploy, Deploy, PatchOperation.Deploy, Original, null, PatchState.Original);
        BackupEntry rolled = Backup("20261206_171000", BackupKind.Launcher, Removal.AddMinutes(4), PatchOperation.Rollback, Original, Helper, PatchState.Modified) with { RolledBackTo = deploy.Id };
        var (_, section) = Open(State(), rolled, deploy);

        Assert.Equal("Before roll back, 2026-12-06 17:09:56", GameFilesPatchWording.BackupTitle(rolled));
        Assert.Equal("Made by rolling back to the deploy of 2026-12-05 19:38:35", GameFilesPatchWording.RolledBackToLine(rolled, [rolled, deploy]));
        Assert.Null(GameFilesPatchWording.RolledBackToLine(deploy, [rolled, deploy]));
        List<string> lines = Named<StackPanel>(section, "BackupList").GetLogicalDescendants().OfType<TextBlock>().Select(block => block.Text ?? string.Empty).ToList();
        Assert.Contains("Made by rolling back to the deploy of 2026-12-05 19:38:35", lines);
        Assert.Equal("Roll back to Before roll back, 2026-12-06 17:09:56", Avalonia.Automation.AutomationProperties.GetName(RowButtons(section)[0]));
    }

    // A launcher backup whose backup.json cannot be read is listed (so the folder is not a mystery) and never offered.
    [AvaloniaFact]
    public void ABackupWhoseRecordCannotBeReadIsShownWithoutARollBackButton()
    {
        var (screen, section) = Open(State());
        section.ListBackupsAction = _ => ActionResult.Success(new Dictionary<string, object?> { [BackupActions.BackupsKey] = Array.Empty<BackupEntry>(), [BackupActions.UnreadableKey] = new[] { "20261206_120000" } });
        screen.Show(State());
        GameFilesScreenTests.Wait(section.BackupsLoading);

        List<string> lines = Named<StackPanel>(section, "BackupList").GetLogicalDescendants().OfType<TextBlock>().Select(block => block.Text ?? string.Empty).ToList();
        Assert.Contains("Backup 20261206_120000 cannot be read", lines);
        Assert.Empty(RowButtons(section));
    }

    // While an operation runs the seconds it has run are shown next to the step (not a live region); they are hidden once it ends.
    [AvaloniaFact]
    public void TheSecondsAnOperationHasRunAreShownWhileItRuns()
    {
        var (_, section) = Open(State(PatchState.Original, helper: null));
        TextBlock elapsed = Named<TextBlock>(section, "OperationElapsed");
        using var reported = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        section.RepairAction = (_, progress) =>
        {
            reported.Set();
            release.Wait(TimeSpan.FromSeconds(10));
            return Operation(PatchOperation.Repair, null, changed: false);
        };
        Assert.False(elapsed.IsVisible);
        Task running = section.RepairAsync(Named<Button>(section, "RepairButton"));
        Assert.True(reported.Wait(TimeSpan.FromSeconds(10)));
        Dispatcher.UIThread.RunJobs();

        Assert.True(elapsed.IsVisible);
        Assert.Equal("0 s", elapsed.Text);
        Assert.Equal(Avalonia.Automation.AutomationLiveSetting.Off, Avalonia.Automation.AutomationProperties.GetLiveSetting(elapsed));
        release.Set();
        GameFilesScreenTests.Wait(running);
        Assert.False(elapsed.IsVisible);
    }

    [AvaloniaFact]
    public void TheStepsReadAsTheConceptsLines()
    {
        Assert.Equal("Backing up current files", GameFilesPatchWording.StepSentence(PatchOperation.Repair, PatchActions.BackingUpStep));
        Assert.Equal("Re-applying the patch from the original DLL", GameFilesPatchWording.StepSentence(PatchOperation.Repair, PatchActions.WritingStep));
        Assert.Equal("Putting the original DLL back and removing the helper", GameFilesPatchWording.StepSentence(PatchOperation.RemovePatch, PatchActions.WritingStep));
        Assert.Equal("Comparing byte for byte", GameFilesPatchWording.StepSentence(null, PatchActions.ComparingStep));
    }
}
