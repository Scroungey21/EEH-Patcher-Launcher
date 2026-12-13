// FILE: launcher/Tests/Screens/StageTests.cs
// WHAT: Headless tests of the stage: the nav selection and its name tag, Tab order and the tag following keyboard focus, the panel's width for the window and the open panel centred at every window size with the sheet's area on it, the panel opening and Escape closing it, and Home's sentence and patch chip from a handed-in patch-state with the files and logs panels hosting their screens; the Saves panel hosting its screen, Home's profile chip opening it, and a pending crash recovery taking over Home's sentence; the confirmation sheet over the open panel (Escape answers it, the panel stays) and the re-read of the patch state after a patch operation; Phase 4: Play's help following the install, the Gameplay and Settings panels hosting their screens, Gameplay's mode reaching Home's chip, the Force quit question on the stage's rust sheet with Cancel focused, and the summary with no recovery follow-up after a confirmed Force quit. The stage's look (theme, motion, focus ring, shadow, tokens) is tested in launcher/Tests/Screens/StageThemeTests.cs.
// ROLE: Tests
// TALKS TO: launcher/App/MainWindow.axaml, launcher/App/MainWindow.axaml.cs, launcher/App/Screens/HomeScreen.axaml, launcher/App/Screens/HomeScreen.axaml.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Tests/Screens/GameFilesScreenTests.cs, launcher/Tests/Screens/SavesScreenTests.cs, launcher/Core/Shapes/PatchState.cs, launcher/Core/Shapes/RecoveryReport.cs, launcher/Tests/Screens/HomeSessionTests.cs, launcher/Tests/Screens/GameplayScreenTests.cs, launcher/Tests/Screens/SettingsScreenTests.cs, launcher/App/Screens/HomeSessionWording.cs, launcher/Core/Actions/LaunchOptionsActions.cs, launcher/App/Screens/GameplayWording.cs, launcher/App/Screens/SettingsScreen.axaml, launcher/App/Screens/SettingsScreen.axaml.cs, launcher/Tests/Screens/ToolsScreenTests.cs, launcher/Tests/Screens/ModsScreenTests.cs
// EDIT HERE: OpenStage (also used by launcher/Tests/Screens/StageThemeTests.cs) turns motion off (MainWindow.SetReducedMotion: every spring jumps), so the assertions see final values without driving frames.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using EEH.Core.Actions;
using EEH.Core.Shapes;
using EEH.Launcher;
using EEH.Launcher.Design;
using EEH.Launcher.Screens;
using Xunit;

namespace EEH.Tests;

public sealed class StageTests
{
    internal const string HomeKey = "home";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    internal static MainWindow OpenStage()
    {
        var window = new MainWindow();
        GameFilesScreenTests.StubActions(window.GameFilesView.PatchSection);
        SavesScreenTests.StubActions(window.SavesView);
        HomeSessionTests.StubActions(window.HomeView);
        GameplayScreenTests.StubActions(window.GameplayView);
        SettingsScreenTests.StubActions(window.SettingsView);
        ToolsScreenTests.StubActions(window.ToolsView);
        ModsScreenTests.StubActions(window.ModsView);
        window.SetReducedMotion(true);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    internal static T Named<T>(MainWindow window, string name) where T : Control =>
        window.FindControl<T>(name) ?? throw new Xunit.Sdk.XunitException($"the stage has no {typeof(T).Name} named {name}");

    internal static void Press(MainWindow window, Control control)
    {
        var centre = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(centre, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    internal static void Choose(MainWindow window, string key)
    {
        window.NavigationRail.FindItem(key)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }


    // ===== 3. RUN: what executes when this file is used =====
    [AvaloniaFact]
    public void HomeNameTagShowsFromTheFirstFrame()
    {
        var window = OpenStage();
        Assert.Equal(HomeKey, window.NavigationRail.SelectedKey);
        Assert.Equal("Home", window.NavigationRail.NameTagText);
        Assert.False(window.IsPanelOpen);
    }

    [AvaloniaFact]
    public void ChoosingEachItemSelectsItAndTheTagShowsItsAccessibleName()
    {
        var window = OpenStage();
        foreach (var item in window.NavigationRail.ItemButtons.ToList())
        {
            string key = Assert.IsType<string>(item.Tag);
            Choose(window, key);
            Assert.Equal(key, window.NavigationRail.SelectedKey);
            Assert.Equal(key, window.CurrentScreen);
            Assert.Contains("selected", item.Classes);
            Assert.Single(window.NavigationRail.ItemButtons, button => button.Classes.Contains("selected"));
            Assert.Equal(AutomationProperties.GetName(item), window.NavigationRail.NameTagText);
            Assert.Equal(key != HomeKey, window.IsPanelOpen);
        }
    }

    // The tag is centred under the chosen item (or held at the -16 overhang limit) using the width of the new name, not the previous one.
    [AvaloniaFact]
    public void NameTagIsCentredUnderTheChosenItemWithItsOwnWidth()
    {
        var window = OpenStage();
        var rail = window.NavigationRail;
        Choose(window, "tuning");
        double longWidth = rail.NameTagWidth;
        foreach (string key in new[] { HomeKey, "saves", "tuning", "settings" })
        {
            Choose(window, key);
            var item = rail.FindItem(key)!;
            double centre = item.TranslatePoint(new Point(item.Bounds.Width / 2, 0), rail)!.Value.X;
            Assert.Equal(Math.Max(rail.MinimumTagLeft, centre - rail.NameTagWidth / 2), rail.NameTagLeft, 3);
        }
        Choose(window, HomeKey);
        Assert.True(rail.NameTagWidth < longWidth, $"the Home tag ({rail.NameTagWidth}) should be narrower than the Gameplay and graphics tag ({longWidth})");
    }

    // The centred panel's width: the concept's 1080 on a normal window, 72 % of a wide one up to 1440, and the window less both edges on a narrow one.
    [Theory]
    [InlineData(1280, 1080)]
    [InlineData(1920, 1382.4)]
    [InlineData(3840, 1440)]
    [InlineData(1000, 944)]
    [InlineData(40, 0)]
    public void ThePanelWidthFollowsTheWindow(double stage, double expected) =>
        Assert.Equal(expected, MainWindow.PanelWidthFor(stage, 28, 1080, 0.72, 1440), 3);

    // The open panel sits in the middle of the window at every size (it was anchored left, leaving a wide gap on the right), and the sheet's area is the panel.
    [AvaloniaTheory]
    [InlineData(1280, 800)]
    [InlineData(1296, 809)]
    [InlineData(1920, 1040)]
    [InlineData(880, 600)]
    public void TheOpenPanelIsCentredAtEverySize(double width, double height)
    {
        var window = OpenStage();
        window.Width = width;
        window.Height = height;
        Dispatcher.UIThread.RunJobs();
        Choose(window, "tuning");
        Dispatcher.UIThread.RunJobs();
        var panel = window.PanelHost;
        double left = panel.TranslatePoint(new Point(0, 0), window)!.Value.X;
        double right = window.Bounds.Width - left - panel.Bounds.Width;
        // Layout rounds a fractional width (1382.4 at 1920) to whole pixels, so the two sides may differ by one.
        Assert.InRange(right - left, -1.01, 1.01);
        Assert.True(left >= 28 - 1, $"the panel is {left} px from the side at {width} x {height}");
        var area = window.ConfirmationSheet.FindControl<Panel>("Area")!.Margin;
        Assert.InRange(area.Left - left, -1.01, 1.01);
        Assert.InRange(area.Right - right, -1.01, 1.01);
    }

    [AvaloniaFact]
    public void PanelOpensAndEscapeClosesIt()
    {
        var window = OpenStage();
        Choose(window, "saves");
        Assert.True(window.IsPanelOpen);
        Assert.True(window.PanelHost.IsVisible);
        Assert.Equal(1, window.PanelHost.Opacity, 3);

        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();

        Assert.False(window.IsPanelOpen);
        Assert.False(window.PanelHost.IsVisible);
        Assert.Equal(HomeKey, window.NavigationRail.SelectedKey);
        Assert.Equal("Home", window.NavigationRail.NameTagText);
    }

    // The concept's DOM puts the top bar first: the first Tab lands on the Home rail item, the next one moves the name tag to the next item.
    [AvaloniaFact]
    public void FirstTabFocusesTheHomeRailItemAndTabMovesTheTag()
    {
        var window = OpenStage();
        var rail = window.NavigationRail;
        window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Same(rail.FindItem(HomeKey), window.FocusManager?.GetFocusedElement());
        window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        var files = rail.FindItem("files")!;
        Assert.Same(files, window.FocusManager?.GetFocusedElement());
        Assert.Equal(AutomationProperties.GetName(files), rail.NameTagText);
        Assert.Equal(HomeKey, rail.SelectedKey);
    }

    // Home's sentence and chip come from the patch-state the stage hands out; the chip opens Game files, which hosts the real screen (no placeholder line).
    [AvaloniaFact]
    public void HomeShowsThePatchStateAndItsChipOpensGameFiles()
    {
        var window = OpenStage();
        Assert.Equal(HomeScreen.CheckingLine, window.HomeView.StatusLine);
        Assert.False(window.HomeView.PatchChipVisible);
        window.ShowInspection(GameFilesScreenTests.Inspection());
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("The offline patch is applied and verified. Ready to play.", window.HomeView.StatusLine);
        Assert.True(window.HomeView.PatchChipVisible);
        Assert.Equal("Applied and verified", window.HomeView.PatchChipText);
        Assert.Equal("Offline patch: Applied and verified", window.HomeView.PatchChipName);
        window.HomeView.FindControl<Button>("PatchChip")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("files", window.CurrentScreen);
        Assert.True(window.GameFilesView.IsVisible);
        Assert.False(window.LogsView.IsVisible);
        Assert.False(Named<TextBlock>(window, "PanelLine").IsVisible);
        Assert.Equal("Applied and verified", window.GameFilesView.PatchSection.FindControl<TextBlock>("PatchTitle")!.Text);
    }

    // The chip is reachable from the keyboard: Tab walks the stage until it lands on it (within one pass of every stop).
    [AvaloniaFact]
    public void TabReachesTheOfflinePatchChip()
    {
        var window = OpenStage();
        window.ShowInspection(GameFilesScreenTests.Inspection());
        Dispatcher.UIThread.RunJobs();
        var chip = window.HomeView.FindControl<Button>("PatchChip")!;
        for (int press = 0; press < 40 && !ReferenceEquals(window.FocusManager?.GetFocusedElement(), chip); press++)
        {
            window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
        }
        Assert.Same(chip, window.FocusManager?.GetFocusedElement());
    }

    // The slow start-up search finishing after a newer request (a Change) must not overwrite it: only the newest patch-state is shown.
    // Both requests pass no folder, so the stage never starts extract-art here.
    [AvaloniaFact]
    public void AnOlderPatchStateFinishingLastIsDropped()
    {
        var window = OpenStage();
        using var release = new ManualResetEventSlim();
        int calls = 0;
        window.ReadPatchStateAction = _ =>
        {
            if (Interlocked.Increment(ref calls) == 1)
            {
                release.Wait(TimeSpan.FromSeconds(10));
                return ActionResult.Failure(ErrorCode.InstallNotFound, "No install was found.");
            }
            return GameFilesScreenTests.Inspection();
        };
        Task older = window.RefreshInspectionAsync(null);
        GameFilesScreenTests.Wait(window.RefreshInspectionAsync(null));
        release.Set();
        GameFilesScreenTests.Wait(older);
        Assert.Equal("The offline patch is applied and verified. Ready to play.", window.HomeView.StatusLine);
        Assert.Equal("Install found", window.GameFilesView.FindControl<TextBlock>("InstallTitle")!.Text);
    }

    // Play is off until the stage knows the install, and its help says why; then it is on with the concept's help.
    [AvaloniaFact]
    public void PlayHelpFollowsTheInstall()
    {
        var window = OpenStage();
        var play = window.HomeView.FindControl<Button>("PlayButton")!;
        Assert.False(play.IsEnabled);
        Assert.Equal(HomeSessionWording.PlayNoInstallHelp, AutomationProperties.GetHelpText(play));
        window.ShowInspection(GameFilesScreenTests.Inspection(folder: "C:\\eeh-no-such-install"));
        Dispatcher.UIThread.RunJobs();
        Assert.True(play.IsEnabled);
        Assert.Equal(HomeSessionWording.PlayHelp, AutomationProperties.GetHelpText(play));
    }

    [AvaloniaFact]
    public void TheLogsPanelHostsTheLogsScreenAndADetectFailureReachesHome()
    {
        var window = OpenStage();
        window.ShowInspection(ActionResult.Failure(ErrorCode.InstallNotFound, "No install was found."));
        Choose(window, "logs");
        Assert.True(window.LogsView.IsVisible);
        Assert.False(window.GameFilesView.IsVisible);
        Assert.False(Named<TextBlock>(window, "PanelLine").IsVisible);
        Assert.Equal(HomeScreen.NotFoundLine, window.HomeView.StatusLine);
        Assert.False(window.HomeView.PatchChipVisible);
    }

    // The sheet opens over the open panel (on Cancel, the question being destructive); Escape answers it with false and leaves the panel open; a second Escape then closes the panel.
    [AvaloniaFact]
    public void EscapeAnswersTheSheetBeforeItClosesThePanel()
    {
        var window = OpenStage();
        Choose(window, "files");
        Task<bool> answer = window.ConfirmationSheet.AskAsync("Remove the offline patch?", "Body", "Remove patch", true);
        Dispatcher.UIThread.RunJobs();
        Assert.True(window.ConfirmationSheet.IsOpen);
        Assert.Same(window.ConfirmationSheet.Cancel, window.FocusManager?.GetFocusedElement());
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.True(answer.IsCompleted);
        Assert.False(answer.Result);
        Assert.True(window.IsPanelOpen);
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.False(window.IsPanelOpen);
    }

    // After a patch operation the stage re-reads the patch state for that install without blanking Home or the card first, and Home's chip follows.
    [AvaloniaFact]
    public void APatchOperationMakesTheStageReReadThePatchState()
    {
        var window = OpenStage();
        window.ShowInspection(GameFilesScreenTests.Inspection(folder: "C:\\eeh-no-such-install"));
        Dispatcher.UIThread.RunJobs();
        string? asked = null;
        window.ReadPatchStateAction = folder =>
        {
            asked = folder;
            return GameFilesScreenTests.Inspection(state: PatchState.Original, folder: "C:\\eeh-no-such-install", helper: null);
        };
        var section = window.GameFilesView.PatchSection;
        section.ConfirmAction = (_, _, _, _) => Task.FromResult(true);
        section.RemovePatchAction = (_, _, _) => ActionResult.Failure(ErrorCode.GameRunning, "Close the game first: epic.exe is running from C:\\eeh-no-such-install. Nothing was changed.");
        GameFilesScreenTests.Wait(section.RemovePatchAsync());
        DateTime limit = DateTime.UtcNow.AddSeconds(10);
        while (window.HomeView.PatchChipText != "Not applied" && DateTime.UtcNow < limit)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(5);
        }
        Assert.Equal("C:\\eeh-no-such-install", asked);
        Assert.Equal("Not applied", window.HomeView.PatchChipText);
        Assert.Equal("Close the game first: epic.exe is running from C:\\eeh-no-such-install. Nothing was changed.", section.FindControl<TextBlock>("OperationStatus")!.Text);
        Assert.Empty(window.ToastStack.Texts);
    }

    // The Saves panel hosts the real screen (no placeholder line); the profile chip shows the active profile and opens Saves.
    [AvaloniaFact]
    public void HomeShowsTheProfileChipAndItOpensSaves()
    {
        var window = OpenStage();
        Assert.False(window.HomeView.ProfileChipVisible);
        GameFilesScreenTests.Wait(window.SavesView.RefreshAsync());
        Assert.True(window.HomeView.ProfileChipVisible);
        Assert.False(window.HomeView.PatchChipVisible);
        Assert.Equal("Main", window.HomeView.ProfileChipText);
        Assert.Equal("Profile: Main", window.HomeView.ProfileChipAccessibleName);
        window.HomeView.FindControl<Button>("ProfileChip")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("saves", window.CurrentScreen);
        Assert.True(window.SavesView.IsVisible);
        Assert.False(Named<TextBlock>(window, "PanelLine").IsVisible);
    }

    // A leftover session sentinel: Home's sentence says so before anything about the patch, and Saves shows the note (start-up reports only).
    [AvaloniaFact]
    public void APendingRecoveryTakesOverHomesSentence()
    {
        var window = OpenStage();
        window.ShowInspection(GameFilesScreenTests.Inspection());
        SavesScreenTests.StubActions(window.SavesView, report: new RecoveryReport(true, false, null, null, null));
        GameFilesScreenTests.Wait(window.SavesView.RefreshAsync());
        Assert.Equal(HomeScreen.RecoveryLine, window.HomeView.StatusLine);
        Assert.True(window.SavesView.IsRecoveryPending);
        Assert.True(window.SavesView.FindControl<Border>("RecoveryNote")!.IsVisible);
    }

    // Gameplay and graphics and Settings are real screens now (no placeholder line); the Appearance segments set the stage's theme.
    [AvaloniaFact]
    public void GameplayAndSettingsPanelsHostTheirScreens()
    {
        var window = OpenStage();
        Choose(window, "tuning");
        Assert.True(window.GameplayView.IsVisible);
        Assert.False(window.SettingsView.IsVisible);
        Assert.False(Named<TextBlock>(window, "PanelLine").IsVisible);
        Choose(window, "settings");
        Assert.True(window.SettingsView.IsVisible);
        Assert.False(window.GameplayView.IsVisible);
        GameFilesScreenTests.Wait(window.SettingsView.Loading);
        window.SettingsView.Theme.Choose(SettingsScreen.LightKey);
        Assert.Equal(ThemeVariant.Light, window.ActualThemeVariant);
        window.KeyPressQwerty(PhysicalKey.L, RawInputModifiers.Control | RawInputModifiers.Shift);
        Assert.Equal(SettingsScreen.DarkKey, window.SettingsView.Theme.SelectedKey);
    }

    // The install the stage found reaches Gameplay, whose mode becomes Home's mode chip; the chip opens Gameplay and graphics.
    [AvaloniaFact]
    public void GameplaysModeReachesHomesChip()
    {
        var window = OpenStage();
        string? asked = null;
        window.GameplayView.ReadAction = folder =>
        {
            asked = folder;
            return ActionResult.Success(new Dictionary<string, object?> { [LaunchOptionsActions.OptionsKey] = GameplayScreenTests.Options() });
        };
        window.ShowInspection(GameFilesScreenTests.Inspection(folder: "C:\\eeh-no-such-install"));
        GameFilesScreenTests.Wait(window.GameplayView.Loading);
        Assert.Equal("C:\\eeh-no-such-install", asked);
        Assert.True(window.HomeView.ModeChipVisible);
        Assert.Equal(GameplayWording.CustomWords, window.HomeView.ModeChipText);
        window.HomeView.FindControl<Button>("ModeChip")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("tuning", window.CurrentScreen);
    }

    // Force quit on the stage: the rust sheet with Cancel focused; Escape ends nothing; Force quit ends the session; the summary shows with no recovery follow-up (a confirmed Force quit removes the sentinel).
    [AvaloniaFact]
    public void ForceQuitAsksOnTheStageSheetWithCancelFocused()
    {
        var window = OpenStage();
        window.ShowInspection(GameFilesScreenTests.Inspection(folder: "C:\\eeh-no-such-install"));
        using var stepSeen = new ManualResetEventSlim(true);
        using var release = new ManualResetEventSlim();
        var home = window.HomeView;
        home.PlayAction = HomeSessionTests.Session(stepSeen, release, []);
        (home.ConfirmAction, home.DismissAction, home.ToastAction) = (window.ConfirmationSheet.AskAsync, window.ConfirmationSheet.Dismiss, window.ToastStack.Show);
        SavesScreenTests.StubActions(window.SavesView, report: new RecoveryReport(false, false, null, null, null));
        Task play = home.PlayAsync();
        HomeSessionTests.Until(() => home.SessionCard.IsTicking);

        home.SessionCard.ForceQuit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.True(window.ConfirmationSheet.IsOpen);
        Assert.Equal(HomeSessionWording.ForceQuitTitle, window.ConfirmationSheet.Title);
        Assert.Same(window.ConfirmationSheet.Cancel, window.FocusManager?.GetFocusedElement());
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        GameFilesScreenTests.Wait(home.LastForceQuit);
        Assert.False(play.IsCompleted);

        home.SessionCard.ForceQuit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        window.ConfirmationSheet.Confirm.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        GameFilesScreenTests.Wait(play);
        HomeSessionTests.Until(() => home.StatusLine == HomeSessionTests.ForcedSentence);
        Assert.False(window.ConfirmationSheet.IsOpen);
        Assert.False(window.SavesView.IsRecoveryPending);
        Assert.Contains(HomeSessionWording.WelcomeToast, window.ToastStack.Texts);
    }

}