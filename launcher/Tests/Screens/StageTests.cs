// FILE: launcher/Tests/Screens/StageTests.cs
// WHAT: Headless tests of the stage: the nav selection and its name tag, Tab order and the tag following keyboard focus, the panel opening and Escape closing it, its unclipped shadow and scroll-edge fade, the theme shortcut and the System theme, reduced motion dropping the pressed scale, the accessibility token swap, and Home's sentence and patch chip from a handed-in patch-state with the files and logs panels hosting their screens; the Saves panel hosting its screen, Home's profile chip opening it, and a pending crash recovery taking over Home's sentence; the confirmation sheet over the open panel (Escape answers it, the panel stays) and the re-read of the patch state after a patch operation.
// ROLE: Tests
// TALKS TO: launcher/App/MainWindow.axaml, launcher/App/MainWindow.axaml.cs, launcher/App/App.axaml, launcher/App/App.axaml.cs, launcher/App/Screens/HomeScreen.axaml, launcher/App/Screens/HomeScreen.axaml.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Tests/Screens/GameFilesScreenTests.cs, launcher/Tests/Screens/SavesScreenTests.cs, launcher/Core/Shapes/PatchState.cs, launcher/Core/Shapes/RecoveryReport.cs
// EDIT HERE: OpenStage turns motion off (MainWindow.SetReducedMotion: every spring jumps), so the assertions see final values without driving frames.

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
using EEH.Core.Shapes;
using EEH.Launcher;
using EEH.Launcher.Design;
using EEH.Launcher.Screens;
using Xunit;

namespace EEH.Tests;

public sealed class StageTests
{
    private const string HomeKey = "home";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    private static MainWindow OpenStage()
    {
        var window = new MainWindow();
        GameFilesScreenTests.StubActions(window.GameFilesView.PatchSection);
        SavesScreenTests.StubActions(window.SavesView);
        window.SetReducedMotion(true);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static T Named<T>(MainWindow window, string name) where T : Control =>
        window.FindControl<T>(name) ?? throw new Xunit.Sdk.XunitException($"the stage has no {typeof(T).Name} named {name}");

    private static void Press(MainWindow window, Control control)
    {
        var centre = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(centre, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Choose(MainWindow window, string key)
    {
        window.NavigationRail.FindItem(key)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    private static Color BrushColour(string key, ThemeVariant variant)
    {
        Assert.True(Application.Current!.TryGetResource(key, variant, out object? found), $"{key} is missing for {variant}");
        return Assert.IsType<SolidColorBrush>(found).Color;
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

    [AvaloniaFact]
    public void ThemeShortcutFlipsDarkAndLight()
    {
        var window = OpenStage();
        Assert.Equal(ThemeVariant.Dark, window.ActualThemeVariant);
        window.KeyPressQwerty(PhysicalKey.L, RawInputModifiers.Control | RawInputModifiers.Shift);
        Assert.Equal(ThemeVariant.Light, window.ActualThemeVariant);
        window.KeyPressQwerty(PhysicalKey.L, RawInputModifiers.Control | RawInputModifiers.Shift);
        Assert.Equal(ThemeVariant.Dark, window.ActualThemeVariant);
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

    // "System" follows the Windows app mode instead of inheriting the application's Dark.
    [AvaloniaFact]
    public void SystemThemeFollowsTheWindowsAppMode()
    {
        Assert.Equal(ThemeVariant.Light, MainWindow.ThemeFor(MainWindow.SystemKey, PlatformThemeVariant.Light));
        Assert.Equal(ThemeVariant.Dark, MainWindow.ThemeFor(MainWindow.SystemKey, PlatformThemeVariant.Dark));
        Assert.Equal(ThemeVariant.Light, MainWindow.ThemeFor(MainWindow.LightKey, PlatformThemeVariant.Dark));
        Assert.Equal(ThemeVariant.Dark, MainWindow.ThemeFor(MainWindow.DarkKey, PlatformThemeVariant.Light));
        var window = OpenStage();
        window.SetTheme(MainWindow.SystemKey);
        Assert.NotEqual(ThemeVariant.Default, window.RequestedThemeVariant);
    }

    // The concept's prefers-reduced-motion block drops the pressed scale.
    [AvaloniaFact]
    public void ReducedMotionDropsThePressedScale()
    {
        var window = OpenStage();
        var home = window.NavigationRail.FindItem(HomeKey)!;
        window.SetReducedMotion(false);
        Press(window, home);
        Assert.NotNull(home.RenderTransform);
        window.MouseUp(default, MouseButton.Left);
        window.SetReducedMotion(true);
        Press(window, home);
        Assert.Null(home.RenderTransform);
    }

    [AvaloniaFact]
    public void HeadFadeShowsOnlyWhileThePanelBodyIsScrolled()
    {
        var window = OpenStage();
        Choose(window, "mods");
        Named<TextBlock>(window, "PanelLine").Text = string.Join(" ", Enumerable.Repeat("A long placeholder line.", 400));
        Dispatcher.UIThread.RunJobs();
        var fade = Named<Border>(window, "HeadFade");
        Assert.Equal(0, fade.Opacity);
        Named<ScrollViewer>(window, "PanelScroll").Offset = new Vector(0, 40);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, fade.Opacity);
        Named<ScrollViewer>(window, "PanelScroll").Offset = default;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(0, fade.Opacity);
    }

    // The concept's focus ring sits 2 px outside the button: the button must not clip it, and Fluent's square adorner must not cover it.
    [AvaloniaFact]
    public void FocusRingIsDrawnOutsideTheButtonWithoutTheFluentAdorner()
    {
        var window = OpenStage();
        foreach (var item in window.NavigationRail.ItemButtons)
        {
            Assert.False(item.ClipToBounds);
            Assert.Null(item.FocusAdorner);
        }
    }

    // CSS draws a box-shadow outside overflow: hidden; in Avalonia the element with the shadow must not clip, or the shadow is clipped away.
    [AvaloniaFact]
    public void PanelShadowIsNotClippedAway()
    {
        var window = OpenStage();
        var panel = Assert.IsType<Border>(window.PanelHost);
        Assert.False(panel.ClipToBounds);
        Assert.True(panel.BoxShadow.Count > 0, "the panel lost its ShadowLg");
        Assert.True(Assert.IsType<Border>(panel.Child).ClipToBounds);
    }

    [AvaloniaFact]
    public void AccessibilitySettingsSwapTheGlassTokensPerTheme()
    {
        var app = Assert.IsType<App>(Application.Current);
        try
        {
            app.ApplyAccessibilityTokens(reducedTransparency: false, highContrast: true);
            Assert.Equal(BrushColour("GlassHighContrastBrush", ThemeVariant.Dark), BrushColour("GlassBrush", ThemeVariant.Dark));
            Assert.Equal(BrushColour("GlassHighContrastBrush", ThemeVariant.Light), BrushColour("GlassBrush", ThemeVariant.Light));
            app.ApplyAccessibilityTokens(reducedTransparency: true, highContrast: false);
            Assert.Equal(BrushColour("GlassReducedTransparencyBrush", ThemeVariant.Dark), BrushColour("GlassBrush", ThemeVariant.Dark));
            Assert.Equal(Color.Parse("#FF221D18"), BrushColour("GlassStrongBrush", ThemeVariant.Dark));
        }
        finally
        {
            app.ApplyAccessibilityTokens(reducedTransparency: false, highContrast: false);
        }
        Assert.Equal(Color.Parse("#8016120E"), BrushColour("GlassBrush", ThemeVariant.Dark));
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
        Assert.Equal("The offline patch is applied and verified. Play is connected in a later phase.", window.HomeView.StatusLine);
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
        Assert.Equal("The offline patch is applied and verified. Play is connected in a later phase.", window.HomeView.StatusLine);
        Assert.Equal("Install found", window.GameFilesView.FindControl<TextBlock>("InstallTitle")!.Text);
    }

    // Play has no flow before Phase 4: its help text says so to a screen reader instead of a silent enabled button.
    [AvaloniaFact]
    public void PlaySaysItIsConnectedLater()
    {
        var window = OpenStage();
        Assert.Equal("Play is connected in a later phase.", AutomationProperties.GetHelpText(window.HomeView.FindControl<Button>("PlayButton")!));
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
        section.RemovePatchAction = (_, _) => ActionResult.Failure(ErrorCode.GameRunning, "Close the game first: epic.exe is running from C:\\eeh-no-such-install. Nothing was changed.");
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
}