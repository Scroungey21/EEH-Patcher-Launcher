// FILE: launcher/Tests/Screens/StageTests.cs
// WHAT: Headless tests of the stage: the nav selection and its name tag, Tab order and the tag following keyboard focus, the panel opening and Escape closing it, its unclipped shadow and scroll-edge fade, the theme shortcut and the System theme, reduced motion dropping the pressed scale, and the accessibility token swap.
// ROLE: Tests
// TALKS TO: launcher/App/MainWindow.axaml, launcher/App/MainWindow.axaml.cs, launcher/App/App.axaml, launcher/App/App.axaml.cs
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
using EEH.Launcher;
using EEH.Launcher.Design;
using Xunit;

namespace EEH.Tests;

public sealed class StageTests
{
    private const string HomeKey = "home";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    private static MainWindow OpenStage()
    {
        var window = new MainWindow();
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
        Choose(window, "saves");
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
}
