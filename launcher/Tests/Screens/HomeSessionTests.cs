// FILE: launcher/Tests/Screens/HomeSessionTests.cs
// WHAT: Headless tests of Home's Phase 4 play loop with stubbed actions (no game, save or install is ever touched): Play's help and state before and after the install is known, the session card's steps, live timer and Force quit offered only while the game runs, the summary and the welcome toast after the session, Force quit asking first (destructive, nothing ends on Cancel, the token cancelled on confirm), the sheet closed when the game ends during the question, a refusal shown plainly with one Repair button for PATCH_NOT_READY and Repair's result, RECOVERY_PENDING saying where to answer, the recovery follow-up and the still-running line, an exception shown as stopped, the mode chip, and the Android cluster's APK record.
// ROLE: Tests
// TALKS TO: launcher/App/Screens/HomeScreen.axaml, launcher/App/Screens/HomeScreen.axaml.cs, launcher/App/Screens/HomeSessionWording.cs, launcher/App/Design/Spring.cs, launcher/Tests/Screens/GameFilesScreenTests.cs, launcher/Core/Actions/PlayActions.cs, launcher/Core/Actions/PatchActions.cs, launcher/Core/Actions/AndroidActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Shapes/SessionLine.cs, launcher/Core/Shapes/SessionState.cs, launcher/Core/Shapes/SessionSummary.cs, launcher/Core/Shapes/SessionEnding.cs, launcher/Core/Shapes/DialogOutcome.cs, launcher/Core/Shapes/ReshadeState.cs, launcher/Core/Shapes/PlayArguments.cs, launcher/Core/Shapes/PatchOperationResult.cs, launcher/Core/Shapes/PatchOperation.cs, launcher/Core/Shapes/ApkRecord.cs, launcher/App/Screens/HomeAndroidWording.cs, launcher/App/Screens/GameplayWording.cs
// EDIT HERE: StubActions makes Play, Repair, the sheet and the APK actions fail the test unless a test opts in; Session gives a stub Play that reports one step, then running, and waits for a release or Force quit.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using EEH.Core.Actions;
using EEH.Core.Shapes;
using EEH.Launcher.Design;
using EEH.Launcher.Screens;
using Xunit;

namespace EEH.Tests;

public sealed class HomeSessionTests
{
    private const string Folder = "C:\\eeh-no-such-install";
    public const string NormalSentence = "Welcome back. The session ended normally and the save was kept.";
    public const string ForcedSentence = "The game was force quit. The backup from before the session is in Saves.";
    public const string ErrorSentence = "The game ended with an error (exit code 1). The backup from before the session is in Saves.";
    private static readonly DateTimeOffset Start = new(2026, 12, 7, 18, 0, 0, TimeSpan.Zero);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // Every action fails the test when called; the stored APK answers "none recorded".
    public static void StubActions(HomeScreen home)
    {
        home.PlayAction = (_, _, _, _) => throw new Xunit.Sdk.XunitException("Play was not stubbed");
        home.RepairAction = (_, _) => throw new Xunit.Sdk.XunitException("Repair was not stubbed");
        home.ConfirmAction = (_, _, _, _) => throw new Xunit.Sdk.XunitException("the sheet was not stubbed");
        home.AndroidSection.RecordApkAction = _ => throw new Xunit.Sdk.XunitException("Record APK was not stubbed");
        home.AndroidSection.ReadApkAction = () => ActionResult.Success(new Dictionary<string, object?> { [AndroidActions.ApkKey] = null });
        home.AndroidSection.PickApkAction = _ => throw new Xunit.Sdk.XunitException("the APK picker was not stubbed");
    }

    private static (Window Window, HomeScreen Home) Open(bool withInstall = true)
    {
        var home = new HomeScreen();
        StubActions(home);
        home.SessionCard.Clock = () => Start;
        var window = new Window { Width = 1280, Height = 800, Content = home };
        Spring.SetReducedMotion(window, true);
        window.Show();
        if (withInstall)
        {
            home.ShowStatus(GameFilesScreenTests.Inspection(folder: Folder));
        }
        Dispatcher.UIThread.RunJobs();
        return (window, home);
    }

    public static void Until(Func<bool> condition)
    {
        DateTime limit = DateTime.UtcNow.AddSeconds(10);
        while (!condition() && DateTime.UtcNow < limit)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(5);
        }
        Assert.True(condition(), "the condition was not reached within 10 s");
    }

    public static ActionResult Summary(SessionEnding ending, string sentence, bool kept) => ActionResult.Success(new Dictionary<string, object?>
    {
        [PlayActions.SessionKey] = new SessionSummary("main", "20261207_180000", 4242, ["-screen-fullscreen", "1"], ReshadeState.Off, Start, Start.AddSeconds(75),
            75, ending == SessionEnding.Normal ? 0 : -1, ending, DialogOutcome.Dismissed, kept, sentence),
    });

    // A stub Play: one backing-up step (then it waits for stepSeen), running, then the end on release (normal) or on Force quit (force_quit).
    public static Func<PlayArguments, IProgress<ProgressLine>, IProgress<SessionLine>, CancellationToken, ActionResult> Session(
        ManualResetEventSlim stepSeen, ManualResetEventSlim release, List<string> folders)
    {
        return (arguments, progress, session, token) =>
        {
            lock (folders)
            {
                folders.Add(arguments.Path ?? string.Empty);
            }
            progress.Report(new ProgressLine(PlayActions.BackingUpStep, 0, 0));
            stepSeen.Wait(TimeSpan.FromSeconds(10));
            session.Report(new SessionLine(SessionState.Running, ProcessId: 4242));
            WaitHandle.WaitAny([release.WaitHandle, token.WaitHandle], TimeSpan.FromSeconds(10));
            return token.IsCancellationRequested ? Summary(SessionEnding.ForceQuit, ForcedSentence, kept: false) : Summary(SessionEnding.Normal, NormalSentence, kept: false);
        };
    }

    private static Button PlayButton(HomeScreen home) => home.FindControl<Button>("PlayButton")!;

    private static Button RepairButton(HomeScreen home) => home.FindControl<Button>("RepairButton")!;

    // ===== 3. RUN: what executes when this file is used =====
    // Before the stage knows the install, Play is off and says why; once it is known, Play is on with the concept's help.
    [AvaloniaFact]
    public void PlayWaitsForTheInstallAndSaysWhy()
    {
        var (_, home) = Open(withInstall: false);
        Assert.False(PlayButton(home).IsEnabled);
        Assert.Equal(HomeSessionWording.PlayNoInstallHelp, AutomationProperties.GetHelpText(PlayButton(home)));
        home.ShowStatus(GameFilesScreenTests.Inspection(folder: Folder));
        Assert.True(PlayButton(home).IsEnabled);
        Assert.Equal(HomeSessionWording.PlayHelp, AutomationProperties.GetHelpText(PlayButton(home)));
        Assert.Equal("The offline patch is applied and verified. Ready to play.", home.StatusLine);
        Assert.Equal(Folder, home.InstallFolder);
    }

    // The whole session: the step on the card, then the timer from 0:00 with Force quit on, the timer following the clock, and at the end the summary, the toast and SessionEnded.
    [AvaloniaFact]
    public void PlayShowsTheSessionCardThenTheSummary()
    {
        var (_, home) = Open();
        using var stepSeen = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var folders = new List<string>();
        var toasts = new List<string>();
        ActionResult? ended = null;
        DateTimeOffset now = Start;
        home.SessionCard.Clock = () => now;
        home.PlayAction = Session(stepSeen, release, folders);
        home.ToastAction = toasts.Add;
        home.SessionEnded += (_, result) => ended = result;

        Task play = home.PlayAsync();
        Until(() => home.SessionCard.LineText == HomeSessionWording.StepSentence(PlayActions.BackingUpStep));
        Assert.True(home.SessionCard.IsVisible);
        Assert.False(home.FindControl<StackPanel>("IdleCluster")!.IsVisible);
        Assert.True(home.IsPlaying);
        Assert.False(PlayButton(home).IsEnabled);
        Assert.False(home.SessionCard.ForceQuit.IsEnabled);
        Assert.Equal(HomeSessionWording.ForceQuitWaitHelp, AutomationProperties.GetHelpText(home.SessionCard.ForceQuit));
        Assert.Equal("0:00", home.SessionCard.TimerText);

        stepSeen.Set();
        Until(() => home.SessionCard.IsTicking);
        Assert.Equal(HomeSessionWording.RunningLine, home.SessionCard.LineText);
        Assert.True(home.SessionCard.ForceQuit.IsEnabled);
        now = Start.AddSeconds(75);
        home.SessionCard.Tick();
        Assert.Equal("1:15", home.SessionCard.TimerText);

        release.Set();
        GameFilesScreenTests.Wait(play);
        Assert.Equal([Folder], folders);
        Assert.False(home.SessionCard.IsVisible);
        Assert.True(home.FindControl<StackPanel>("IdleCluster")!.IsVisible);
        Assert.False(home.SessionCard.IsTicking);
        Assert.False(home.IsPlaying);
        Assert.Equal(NormalSentence, home.StatusLine);
        Assert.Equal([HomeSessionWording.WelcomeToast], toasts);
        Assert.True(ended?.Ok);
        Assert.True(PlayButton(home).IsEnabled);
        Assert.False(RepairButton(home).IsVisible);
    }

    // Focus is never lost: Play (pressed from the keyboard) hides itself, so the card takes focus, then Force quit once the game runs, then Play after the end.
    // The timer has tabular figures and is not a live region (only the session line is).
    [AvaloniaFact]
    public void FocusFollowsTheSessionAndTheTimerKeepsItsWidth()
    {
        var (window, home) = Open();
        using var stepSeen = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        home.PlayAction = Session(stepSeen, release, []);
        home.ToastAction = _ => { };
        PlayButton(home).Focus(NavigationMethod.Tab);
        Task play = home.PlayAsync(NavigationMethod.Tab);
        Until(() => home.SessionCard.LineText == HomeSessionWording.StepSentence(PlayActions.BackingUpStep));
        Assert.Same(home.SessionCard, window.FocusManager?.GetFocusedElement());
        stepSeen.Set();
        Until(() => home.SessionCard.IsTicking);
        Assert.Same(home.SessionCard.ForceQuit, window.FocusManager?.GetFocusedElement());
        release.Set();
        GameFilesScreenTests.Wait(play);
        Assert.Same(PlayButton(home), window.FocusManager?.GetFocusedElement());
        var timer = home.SessionCard.FindControl<TextBlock>("SessionTimer")!;
        Assert.Contains(timer.FontFeatures!, feature => feature.Tag == "tnum" && feature.Value == 1);
        Assert.Equal(AutomationLiveSetting.Off, AutomationProperties.GetLiveSetting(timer));
        Assert.Equal("Session time", AutomationProperties.GetHelpText(timer));
        Assert.NotEqual(AutomationLiveSetting.Off, AutomationProperties.GetLiveSetting(home.SessionCard.FindControl<TextBlock>("SessionLine")!));
    }

    // Force quit asks first with the destructive (rust, Cancel-first) sheet; Cancel ends nothing; confirm cancels the token and the summary says force quit.
    [AvaloniaFact]
    public void ForceQuitAsksFirstAndOnlyAConfirmEndsTheGame()
    {
        var (_, home) = Open();
        using var stepSeen = new ManualResetEventSlim(true);
        using var release = new ManualResetEventSlim();
        var questions = new List<(string Title, string Body, string Confirm, bool Destructive)>();
        var answers = new Queue<bool>([false, true]);
        home.PlayAction = Session(stepSeen, release, []);
        home.ConfirmAction = (title, body, confirm, destructive) =>
        {
            questions.Add((title, body, confirm, destructive));
            return Task.FromResult(answers.Dequeue());
        };
        home.ToastAction = _ => { };

        Task play = home.PlayAsync();
        Until(() => home.SessionCard.IsTicking);
        home.SessionCard.ForceQuit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        GameFilesScreenTests.Wait(home.LastForceQuit);
        Assert.False(play.IsCompleted);
        Assert.Equal(HomeSessionWording.RunningLine, home.SessionCard.LineText);
        Assert.Equal((HomeSessionWording.ForceQuitTitle, HomeSessionWording.ForceQuitBody, HomeSessionWording.ForceQuitConfirm, true), questions[0]);

        home.SessionCard.ForceQuit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        GameFilesScreenTests.Wait(home.LastForceQuit);
        GameFilesScreenTests.Wait(play);
        Assert.Equal(2, questions.Count);
        Assert.Equal(ForcedSentence, home.StatusLine);
        Assert.False(home.SessionCard.IsVisible);
    }

    // The game ends while the Force quit question is open: the sheet is dismissed and the later answer changes nothing.
    [AvaloniaFact]
    public void TheGameEndingDuringTheQuestionClosesTheSheet()
    {
        var (_, home) = Open();
        using var stepSeen = new ManualResetEventSlim(true);
        using var release = new ManualResetEventSlim();
        var answer = new TaskCompletionSource<bool>();
        int dismissed = 0;
        home.PlayAction = Session(stepSeen, release, []);
        home.ConfirmAction = (_, _, _, _) => answer.Task;
        home.DismissAction = () => { dismissed++; answer.TrySetResult(false); };
        home.ToastAction = _ => { };

        Task play = home.PlayAsync();
        Until(() => home.SessionCard.IsTicking);
        home.SessionCard.ForceQuit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        release.Set();
        GameFilesScreenTests.Wait(play);
        GameFilesScreenTests.Wait(home.LastForceQuit);
        Assert.Equal(1, dismissed);
        Assert.Equal(NormalSentence, home.StatusLine);
    }

    // PATCH_NOT_READY: the core's sentence plainly and one Repair button; Repair runs on the same install, shows its result and tells the stage.
    [AvaloniaFact]
    public void PatchNotReadyOffersOneRepair()
    {
        var (_, home) = Open();
        const string Refusal = "The offline patch is not applied. Open Game files to repair it. Nothing was started.";
        home.PlayAction = (_, _, _, _) => ActionResult.Failure(ErrorCode.PatchNotReady, Refusal);
        string? repairedFolder = null;
        string? reported = null;
        home.RepairAction = (folder, _) =>
        {
            repairedFolder = folder;
            return ActionResult.Success(new Dictionary<string, object?> { [PatchActions.OperationKey] = new PatchOperationResult(PatchOperation.Repair, false, null, [], null) });
        };
        home.PatchRepaired += (_, folder) => reported = folder;

        GameFilesScreenTests.Wait(home.PlayAsync());
        Assert.Equal(Refusal, home.StatusLine);
        Assert.True(RepairButton(home).IsVisible);
        Assert.Equal(HomeSessionWording.RepairName, AutomationProperties.GetName(RepairButton(home)));

        GameFilesScreenTests.Wait(home.RepairAsync());
        Assert.Equal(Folder, repairedFolder);
        Assert.Equal(Folder, reported);
        Assert.Equal("Nothing to repair: the game files already equal a fresh patch of the original.", home.StatusLine);
        Assert.False(RepairButton(home).IsVisible);
    }

    // Other refusals have no button; RECOVERY_PENDING says where to answer; an exception in Play is shown as stopped, never thrown.
    [AvaloniaFact]
    public void RefusalsAndExceptionsArePlainLines()
    {
        var (_, home) = Open();
        home.PlayAction = (_, _, _, _) => ActionResult.Failure(ErrorCode.RecoveryPending, "The last session did not end normally.");
        GameFilesScreenTests.Wait(home.PlayAsync());
        Assert.Equal($"The last session did not end normally. {HomeSessionWording.AnswerNoteFirst}", home.StatusLine);
        Assert.False(RepairButton(home).IsVisible);

        home.PlayAction = (_, _, _, _) => throw new InvalidOperationException("disk gone");
        GameFilesScreenTests.Wait(home.PlayAsync());
        Assert.Equal(HomeSessionWording.StoppedSentence("disk gone"), home.StatusLine);
        Assert.False(home.SessionCard.IsVisible);
        Assert.True(PlayButton(home).IsEnabled);
    }

    // A summary that kept the sentinel (only an error exit does since the Phase 4 fix): once Saves reports the note, Home adds where to answer it; a fresh status read clears the summary.
    [AvaloniaFact]
    public void AKeptSessionAddsTheRecoveryFollowUp()
    {
        var (_, home) = Open();
        home.PlayAction = (_, _, _, _) => Summary(SessionEnding.ExitedWithError, ErrorSentence, kept: true);
        home.ToastAction = _ => { };
        GameFilesScreenTests.Wait(home.PlayAsync());
        home.ShowSaves("Main", null, recoveryWaiting: true);
        Assert.Equal(HomeSessionWording.WithRecovery(ErrorSentence), home.StatusLine);
        home.ShowStatus(null);
        Assert.Equal(HomeScreen.RecoveryLine, home.StatusLine);
        home.ShowSaves("Main", null, recoveryWaiting: true, gameRunning: true);
        Assert.Equal(HomeSessionWording.RecoveryRunningLine, home.StatusLine);
    }

    // Answering the note (Keep current or Restore backup in Saves) clears the refusal or summary that pointed to it; Home shows the patch state again.
    [AvaloniaFact]
    public void AnsweringTheNoteClearsTheLineThatPointedToIt()
    {
        var (_, home) = Open();
        home.ShowSaves("Main", null, recoveryWaiting: true);
        home.PlayAction = (_, _, _, _) => ActionResult.Failure(ErrorCode.RecoveryPending, "The last session did not end normally.");
        GameFilesScreenTests.Wait(home.PlayAsync());
        Assert.Equal($"The last session did not end normally. {HomeSessionWording.AnswerNoteFirst}", home.StatusLine);
        home.ShowSaves("Main", null, recoveryWaiting: false);
        Assert.Equal("The offline patch is applied and verified. Ready to play.", home.StatusLine);
    }

    // The mode chip shows the mode words from Gameplay and opens the same panel as the launch options button.
    [AvaloniaFact]
    public void TheModeChipShowsTheModeAndOpensLaunchOptions()
    {
        var (_, home) = Open();
        Assert.False(home.ModeChipVisible);
        int opened = 0;
        home.LaunchOptionsChosen += (_, _) => opened++;
        home.ShowMode(GameplayWording.FaithfulWords);
        Assert.True(home.ModeChipVisible);
        Assert.Equal("Faithful restoration", home.ModeChipText);
        home.FindControl<Button>("ModeChip")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(1, opened);
        home.ShowMode(null);
        Assert.False(home.ModeChipVisible);
    }

    // Android: the concept's waiting line; Choose APK file records the picked file and shows its name and hash; a cancelled picker records nothing.
    [AvaloniaFact]
    public void TheAndroidClusterRecordsTheChosenApk()
    {
        var (_, home) = Open();
        home.SetPlatform(true);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(HomeAndroidWording.AndroidLine, home.StatusLine);
        Assert.True(home.AndroidSection.IsVisible);
        var android = home.AndroidSection;
        var recorded = new List<string>();
        var record = new ApkRecord("C:\\eeh-no-such-apk\\EEH.apk", "ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789", 1024, Start);
        android.RecordApkAction = file =>
        {
            recorded.Add(file);
            return ActionResult.Success(new Dictionary<string, object?> { [AndroidActions.ApkKey] = record });
        };
        android.PickApkAction = _ => Task.FromResult<string?>(null);
        GameFilesScreenTests.Wait(android.ChooseApkAsync());
        Assert.Empty(recorded);
        Assert.Equal(string.Empty, android.StatusLine);

        android.PickApkAction = _ => Task.FromResult<string?>(record.Path);
        GameFilesScreenTests.Wait(android.ChooseApkAsync());
        Assert.Equal([record.Path], recorded);
        Assert.Equal(HomeAndroidWording.ApkLine(record), android.StatusLine);
        Assert.Contains("EEH.apk", android.StatusLine);
        Assert.Contains("abcdef012345", android.StatusLine);
    }
}
