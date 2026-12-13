// FILE: launcher/Tests/Screens/SettingsScreenTests.cs
// WHAT: Headless tests of the Settings screen with stubbed settings actions (settings.json is never touched): the "Return to launcher" switch shows the stored value, a flip writes it and says what happens next, a failed write puts the switch back with the reason, the Appearance segments raise the theme choice and follow the stage's theme without raising it again, and (Phase 6) the repository check switch starts off, writes a flip and goes back on a failed write.
// ROLE: Tests
// TALKS TO: launcher/App/Screens/SettingsScreen.axaml, launcher/App/Screens/SettingsScreen.axaml.cs, launcher/App/Design/Spring.cs, launcher/Tests/Screens/GameFilesScreenTests.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs
// EDIT HERE: StubActions reads "on" and fails the test on a write unless a test opts in.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using EEH.Core.Shapes;
using EEH.Launcher;
using EEH.Launcher.Design;
using EEH.Launcher.Screens;
using Xunit;

namespace EEH.Tests;

public sealed class SettingsScreenTests
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static void StubActions(SettingsScreen screen, bool stored = true)
    {
        screen.ReadReturnAction = () => stored;
        screen.SetReturnAction = _ => throw new Xunit.Sdk.XunitException("the settings write was not stubbed");
        screen.ReadCheckAction = () => false;
        screen.SetCheckAction = _ => throw new Xunit.Sdk.XunitException("the repository check write was not stubbed");
    }

    private static SettingsScreen Open(bool stored)
    {
        var screen = new SettingsScreen();
        StubActions(screen, stored);
        var window = new Window { Width = 1080, Height = 800, Content = screen };
        Spring.SetReducedMotion(window, true);
        window.Show();
        GameFilesScreenTests.Wait(screen.RefreshAsync());
        return screen;
    }

    // ===== 3. RUN: what executes when this file is used =====
    [AvaloniaFact]
    public void TheReturnSwitchShowsTheStoredValueAndWritesAFlip()
    {
        var screen = Open(stored: false);
        Assert.False(screen.ReturnToLauncher);
        var written = new List<bool>();
        screen.SetReturnAction = on =>
        {
            written.Add(on);
            return ActionResult.Success(new Dictionary<string, object?>());
        };
        screen.ReturnToLauncherSwitch.IsChecked = true;
        GameFilesScreenTests.Wait(screen.LastChange);
        Assert.Equal([true], written);
        Assert.True(screen.ReturnToLauncher);
        Assert.Equal(SettingsScreen.ReturnOnLine, screen.StatusLine);
        Assert.True(screen.ReturnToLauncherSwitch.IsEnabled);
        screen.ReturnToLauncherSwitch.IsChecked = false;
        GameFilesScreenTests.Wait(screen.LastChange);
        Assert.Equal([true, false], written);
        Assert.Equal(SettingsScreen.ReturnOffLine, screen.StatusLine);
    }

    [AvaloniaFact]
    public void AFailedWritePutsTheSwitchBack()
    {
        var screen = Open(stored: true);
        screen.SetReturnAction = _ => ActionResult.Failure(ErrorCode.Internal, "settings.json is read-only");
        screen.ReturnToLauncherSwitch.IsChecked = false;
        GameFilesScreenTests.Wait(screen.LastChange);
        Assert.True(screen.ReturnToLauncher);
        Assert.Contains("settings.json is read-only", screen.StatusLine);
    }

    [AvaloniaFact]
    public void TheThemeSegmentsRaiseTheChoiceAndFollowTheStage()
    {
        var screen = Open(stored: true);
        var chosen = new List<string>();
        screen.ThemeChosen += (_, key) => chosen.Add(key);
        screen.Theme.Choose(SettingsScreen.LightKey);
        Assert.Equal([SettingsScreen.LightKey], chosen);
        screen.ShowTheme(SettingsScreen.LightKey);
        Assert.Single(chosen);
        Assert.Equal(SettingsScreen.LightKey, screen.Theme.SelectedKey);
    }

    // Phase 6: "Check mod repositories automatically" starts off (BUILD_PROMPT 5.9) and a flip writes it with what it means.
    [AvaloniaFact]
    public void TheRepositoryCheckStartsOffAndWritesAFlip()
    {
        var screen = Open(stored: true);
        Assert.False(screen.RepositoryCheck.IsChecked);
        var written = new List<bool>();
        screen.SetCheckAction = on =>
        {
            written.Add(on);
            return ActionResult.Success(new Dictionary<string, object?>());
        };
        screen.RepositoryCheck.IsChecked = true;
        GameFilesScreenTests.Wait(screen.LastChange);
        Assert.Equal([true], written);
        Assert.Equal(SettingsScreen.CheckOnLine, screen.StatusLine);
        screen.SetCheckAction = _ => ActionResult.Failure(ErrorCode.Internal, "settings.json is read-only");
        screen.RepositoryCheck.IsChecked = false;
        GameFilesScreenTests.Wait(screen.LastChange);
        Assert.True(screen.RepositoryCheck.IsChecked);
        Assert.Contains("settings.json is read-only", screen.StatusLine);
    }
}