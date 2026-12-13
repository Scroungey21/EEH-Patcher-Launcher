// FILE: launcher/Tests/Screens/GameFilesScreenTests.cs
// WHAT: Headless tests of the Game files screen with stubbed data (no real files): the detected install, engine line and patch state as the concept shows them, the "Game not found" layout, Check files progress and result through a stubbed action, the result sentences, and the keyboard path to each control. Every patch action of the section is a stub that fails the test when called (StubActions), so no test can reach a game folder.
// ROLE: Tests
// TALKS TO: launcher/App/Screens/GameFilesScreen.axaml, launcher/App/Screens/GameFilesScreen.axaml.cs, launcher/App/Screens/GameFilesPatchSection.axaml, launcher/App/Screens/GameFilesPatchSection.axaml.cs, launcher/App/Design/Spring.cs, launcher/Core/Actions/BackupActions.cs, launcher/Core/Shapes/BackupEntry.cs, launcher/Core/Shapes/PatchJournal.cs, launcher/Core/Actions/InstallActions.cs, launcher/Core/Actions/PatchActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/Install.cs, launcher/Core/Shapes/InstallSource.cs, launcher/Core/Shapes/FileCheckResult.cs, launcher/Core/Shapes/FileDifference.cs, launcher/Core/Shapes/FileDifferenceKind.cs, launcher/Core/Shapes/FileOwner.cs, launcher/Core/Shapes/PatchCounts.cs, launcher/Core/Shapes/PatchState.cs, launcher/Core/Shapes/PatchStatus.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/App/Screens/GameFilesPatchWording.cs
// EDIT HERE: the hashes are today's real ones (launcher/DECISIONS.md, Phase 1), so the short hashes match the concept's snapshot. Change, the Steam link and the folder picker are never clicked here.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using EEH.Core.Actions;
using EEH.Core.Shapes;
using EEH.Launcher.Design;
using EEH.Launcher.Screens;
using Xunit;

namespace EEH.Tests;

public sealed class GameFilesScreenTests
{
    private const string Live = "7DEA6F83B04B54EB65CA92E80D67BA65444B22EDA580584596F95BC01DBC04CC";
    private const string Original = "B1FE16AB7CD4E50645F21EAC5E01959625D7B4AE07B2433C250B3669CF5DE3B2";
    private const string Helper = "C445E6ED772199D7C0B6B98909D57B9F4E61FFA2E14CF24A25154FAA4C18A235";
    private const string Folder = "H:\\Projects\\Elements Epic Heroes - Steam Copy";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static ActionResult Inspection(InstallSource source = InstallSource.Argument, PatchState state = PatchState.PatchedVerified, string folder = Folder,
        string? original = Original, string? helper = Helper, PatchJournal? interrupted = null)
    {
        var install = new Install(folder, source, "4.6.3f1", 32, folder + "\\restoration");
        var patch = new PatchStatus(state, "Assembly-CSharp.dll is the patcher's output from the original, proved by verify run 20261205_193835_verify_build.",
            state == PatchState.Original ? original : Live, original, Live, helper, new PatchCounts(82, 81, 1, 0), "20261205_193835_verify_build", null, interrupted);
        return ActionResult.Success(new Dictionary<string, object?> { [InstallActions.InstallKey] = install, [PatchActions.PatchKey] = patch });
    }

    public static void Wait(Task task)
    {
        DateTime limit = DateTime.UtcNow.AddSeconds(10);
        while (!task.IsCompleted && DateTime.UtcNow < limit)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(5);
        }
        Dispatcher.UIThread.RunJobs();
        Assert.True(task.IsCompleted, "the screen's task did not finish");
    }

    // Every action of the patch section fails the test when called; the backups list is empty. A test opts in to the actions it needs.
    public static void StubActions(GameFilesPatchSection section)
    {
        section.VerifyAction = (_, _) => throw new Xunit.Sdk.XunitException("Verify was not stubbed");
        section.RepairAction = (_, _) => throw new Xunit.Sdk.XunitException("Repair was not stubbed");
        section.RemovePatchAction = (_, _, _) => throw new Xunit.Sdk.XunitException("Remove patch was not stubbed");
        section.RollbackAction = (_, _, _) => throw new Xunit.Sdk.XunitException("Roll back was not stubbed");
        section.ListBackupsAction = _ => ActionResult.Success(new Dictionary<string, object?> { [BackupActions.BackupsKey] = Array.Empty<BackupEntry>() });
    }

    public static (Window Window, GameFilesScreen Screen) Open(ActionResult? inspection)
    {
        var screen = new GameFilesScreen();
        StubActions(screen.PatchSection);
        screen.PatchSection.ConfirmAction = (_, _, _, _) => throw new Xunit.Sdk.XunitException("the sheet was not stubbed");
        var window = new Window { Width = 1080, Height = 900, Content = new ScrollViewer { Content = screen } };
        Spring.SetReducedMotion(window, true);
        window.Show();
        screen.Show(inspection);
        Dispatcher.UIThread.RunJobs();
        return (window, screen);
    }

    private static T Named<T>(GameFilesScreen screen, string name) where T : Control =>
        screen.FindControl<T>(name) ?? screen.PatchSection.FindControl<T>(name) ?? throw new Xunit.Sdk.XunitException($"Game files has no {typeof(T).Name} named {name}");

    private static string TextOf(GameFilesScreen screen, string name) => Named<TextBlock>(screen, name).Text ?? string.Empty;

    private static FileDifference Difference(string path, FileDifferenceKind kind, FileOwner owner) =>
        new(path, kind, owner, Original, kind == FileDifferenceKind.Missing ? null : Live, 10, kind == FileDifferenceKind.Missing ? null : 12);

    // ===== 3. RUN: what executes when this file is used =====
    [AvaloniaFact]
    public void ShowsTheDetectedInstallEngineAndPatchStateAsTheConceptDoes()
    {
        var (_, screen) = Open(Inspection());
        Assert.Equal("Install found", TextOf(screen, "InstallTitle"));
        Assert.Equal(Folder, TextOf(screen, "InstallLine"));
        Assert.Equal("Unity 4.6.3f1, 32-bit", TextOf(screen, "EngineLine"));
        Assert.Equal("Applied and verified", TextOf(screen, "PatchTitle"));
        Assert.Equal("Assembly-CSharp 7dea6f83b04b54eb   EEHOffline c445e6ed772199d7", TextOf(screen, "PatchHashes"));
        Assert.Equal("82 patches: 81 change the game, 1 has no effect (ISS-003)", TextOf(screen, "PatchSummary"));
        Assert.Contains("ok", Named<Border>(screen, "PatchIcon").Classes);
        Assert.Equal("Change", Named<Button>(screen, "ChangeButton").Content);
        Assert.True(Named<Button>(screen, "CheckButton").IsEnabled);
        Assert.True(Named<Button>(screen, "VerifyButton").IsEnabled);
        Assert.False(Named<Button>(screen, "RepairButton").IsEnabled);
        Assert.True(Named<Button>(screen, "RemovePatchButton").IsEnabled);
        Assert.Equal(string.Empty, TextOf(screen, "OperationStatus"));
        Assert.False(Named<Border>(screen, "InterruptedNote").IsVisible);
        Assert.False(Named<Button>(screen, "SteamVerifyButton").IsVisible);
    }

    [AvaloniaFact]
    public void OffersSteamVerifyOnlyForASteamLibraryInstall()
    {
        var (_, screen) = Open(Inspection(InstallSource.SteamLibrary, PatchState.Original));
        Assert.True(Named<Button>(screen, "SteamVerifyButton").IsVisible);
        Assert.Equal("Not applied", TextOf(screen, "PatchTitle"));
        Assert.Contains("warn", Named<Border>(screen, "PatchIcon").Classes);
    }

    [AvaloniaFact]
    public void GameNotFoundShowsTheMessageAndAsksForTheFolder()
    {
        const string message = "No install was found in the last used folder or the Steam libraries. Choose the game folder.";
        var (_, screen) = Open(ActionResult.Failure(ErrorCode.InstallNotFound, message));
        Assert.Equal("Game not found", TextOf(screen, "InstallTitle"));
        Assert.Equal(message, TextOf(screen, "InstallLine"));
        Assert.Equal("Choose folder", Named<Button>(screen, "ChangeButton").Content);
        Assert.False(Named<Border>(screen, "EngineItem").IsVisible);
        Assert.False(Named<Button>(screen, "CheckButton").IsEnabled);
        Assert.Equal("Choose the game folder first.", TextOf(screen, "CheckStatus"));
        Assert.Equal("Not checked", TextOf(screen, "PatchTitle"));
        Assert.Equal(string.Empty, TextOf(screen, "PatchSummary"));
    }

    // The stubbed check reports progress, then waits until the test has seen it; the bar and the status line follow, then the result and its list appear.
    [AvaloniaFact]
    public void CheckFilesShowsLiveProgressThenThePlainResult()
    {
        var (_, screen) = Open(Inspection());
        using var reported = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        string? checkedFolder = null;
        var result = new FileCheckResult("baseline_20261205_174743", 4, 1,
            [Difference("epic_Data/Managed/Assembly-CSharp.dll", FileDifferenceKind.Changed, FileOwner.Patch)], [],
            [Difference("epic_Data/level0", FileDifferenceKind.Changed, FileOwner.Unowned), Difference("epic.exe", FileDifferenceKind.Missing, FileOwner.Unowned)]);
        screen.CheckFilesAction = (folder, progress, _) =>
        {
            checkedFolder = folder;
            progress.Report(new ProgressLine(InstallActions.HashingStep, 1, 4));
            reported.Set();
            release.Wait(TimeSpan.FromSeconds(10));
            progress.Report(new ProgressLine(InstallActions.HashingStep, 4, 4));
            return ActionResult.Success(new Dictionary<string, object?> { [InstallActions.FilesKey] = result });
        };
        Task running = screen.CheckFilesAsync();
        Assert.True(reported.Wait(TimeSpan.FromSeconds(10)));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Hashing game files: 1 of 4", TextOf(screen, "CheckStatus"));
        Assert.Equal(0.25, ((ScaleTransform)Named<Border>(screen, "CheckBar").RenderTransform!).ScaleX, 3);
        Assert.True(Named<Button>(screen, "CheckButton").IsEnabled);
        Assert.Equal("Cancel", Named<Button>(screen, "CheckButton").Content);
        Assert.Equal(AutomationLiveSetting.Off, AutomationProperties.GetLiveSetting(Named<TextBlock>(screen, "CheckStatus")));
        Assert.False(Named<Button>(screen, "ChangeButton").IsEnabled);
        release.Set();
        Wait(running);
        Assert.Equal(Folder, checkedFolder);
        Assert.Equal("2 files changed that nothing should change:", TextOf(screen, "CheckStatus"));
        Assert.Equal(1, ((ScaleTransform)Named<Border>(screen, "CheckBar").RenderTransform!).ScaleX, 3);
        Assert.Equal(3, Named<StackPanel>(screen, "CheckItems").Children.Count);
        Assert.True(Named<Button>(screen, "CheckButton").IsEnabled);
        Assert.Equal("Check files", Named<Button>(screen, "CheckButton").Content);
        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(Named<TextBlock>(screen, "CheckStatus")));
    }

    [AvaloniaFact]
    public void CheckFilesShowsTheErrorSentence()
    {
        var (_, screen) = Open(Inspection());
        screen.CheckFilesAction = (_, _, _) => ActionResult.Failure(ErrorCode.BaselineMissing, "There is no restoration baseline next to this install.");
        Wait(screen.CheckFilesAsync());
        Assert.Equal("There is no restoration baseline next to this install.", TextOf(screen, "CheckStatus"));
        Assert.Single(Named<StackPanel>(screen, "CheckItems").Children);
    }

    // Cancel stops the running check through its token: the stub waits for the cancellation and returns what the real action returns.
    [AvaloniaFact]
    public void CancelStopsTheCheckThroughItsToken()
    {
        var (_, screen) = Open(Inspection());
        using var started = new ManualResetEventSlim();
        bool sawCancel = false;
        screen.CheckFilesAction = (_, _, cancellation) =>
        {
            started.Set();
            sawCancel = cancellation.WaitHandle.WaitOne(TimeSpan.FromSeconds(10));
            return ActionResult.Failure(ErrorCode.Cancelled, "Check files was stopped before it finished; nothing was changed.");
        };
        Task running = screen.CheckFilesAsync();
        Assert.True(started.Wait(TimeSpan.FromSeconds(10)));
        Dispatcher.UIThread.RunJobs();
        Assert.True(screen.IsChecking);
        Wait(screen.CheckOrCancelAsync());
        Wait(running);
        Assert.True(sawCancel);
        Assert.False(screen.IsChecking);
        Assert.Equal("Check files was stopped before it finished; nothing was changed.", TextOf(screen, "CheckStatus"));
        Assert.Equal("Check files", Named<Button>(screen, "CheckButton").Content);
    }

    // The stage re-read the install while a check ran (another folder): the old check's result is not shown for the new folder.
    [AvaloniaFact]
    public void AResultForAnotherFolderIsDropped()
    {
        var (_, screen) = Open(Inspection());
        using var release = new ManualResetEventSlim();
        screen.CheckFilesAction = (_, _, _) =>
        {
            release.Wait(TimeSpan.FromSeconds(10));
            return ActionResult.Failure(ErrorCode.BaselineMissing, "There is no restoration baseline next to this install.");
        };
        Task running = screen.CheckFilesAsync();
        screen.Show(null);
        release.Set();
        Wait(running);
        Assert.NotEqual("There is no restoration baseline next to this install.", TextOf(screen, "CheckStatus"));
    }

    [AvaloniaTheory]
    [InlineData(FileDifferenceKind.Changed, "changed")]
    [InlineData(FileDifferenceKind.Missing, "missing")]
    [InlineData(FileDifferenceKind.Unreadable, "could not be read")]
    public void EachDifferenceKindHasItsBadge(FileDifferenceKind kind, string badge)
    {
        Assert.Equal(badge, GameFilesScreen.BadgeOf(kind));
    }

    // Steam's Verify integrity puts the original files back; the warning stands beside the link whenever the link is shown. The note says it once.
    [AvaloniaFact]
    public void TheSteamLinkCarriesItsWarning()
    {
        var (_, steam) = Open(Inspection(InstallSource.SteamLibrary));
        Assert.True(Named<TextBlock>(steam, "SteamVerifyWarning").IsVisible);
        Assert.Contains("removes the offline patch", TextOf(steam, "SteamVerifyWarning"));
        var (_, copy) = Open(Inspection());
        Assert.False(Named<TextBlock>(copy, "SteamVerifyWarning").IsVisible);
        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(Named<TextBlock>(copy, "PatchReason")));
    }

    [AvaloniaFact]
    public void ResultSentencesFollowTheRealLists()
    {
        FileDifference patch = Difference("epic_Data/Managed/EEHOffline.dll", FileDifferenceKind.Changed, FileOwner.Patch);
        FileDifference log = Difference("epic_Data/output_log.txt", FileDifferenceKind.Changed, FileOwner.GameLog);
        Assert.Equal("All 156 files checked against the restoration baseline. Only files owned by the patch differ. The game's own log changed, as it does at every start.",
            GameFilesScreen.ResultSentence(new FileCheckResult("b", 156, 153, [patch, patch], [log], [])));
        Assert.Equal("All 156 files checked against the restoration baseline. None of them differ.",
            GameFilesScreen.ResultSentence(new FileCheckResult("b", 156, 156, [], [], [])));
        Assert.Equal("1 file changed that nothing should change:",
            GameFilesScreen.ResultSentence(new FileCheckResult("b", 156, 155, [], [], [log with { Owner = FileOwner.Unowned }])));
        Assert.Equal("3 patches: 1 changes the game, 2 have no effect (ISS-003)", GameFilesPatchWording.CountsText(new PatchCounts(3, 1, 2, 0)));
    }

    // Tab reaches every enabled control in reading order; Repair (off on a verified patch) is skipped, and an empty backups list has no button.
    [AvaloniaFact]
    public void TabReachesEachControlInOrder()
    {
        var (window, screen) = Open(Inspection(InstallSource.SteamLibrary));
        var expected = new[] { "ChangeButton", "CheckButton", "SteamVerifyButton", "VerifyButton", "RemovePatchButton" }.Select(name => (object?)Named<Button>(screen, name)).ToList();
        var reached = new List<object?>();
        for (int press = 0; press < expected.Count; press++)
        {
            window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            reached.Add(window.FocusManager?.GetFocusedElement());
        }
        Assert.Equal(expected, reached);
    }
}
