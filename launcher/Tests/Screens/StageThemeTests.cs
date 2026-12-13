// FILE: launcher/Tests/Screens/StageThemeTests.cs
// WHAT: Headless tests of the stage's look: the theme shortcut and the System theme, reduced motion dropping the pressed scale and hiding the session card's pulse ring, the scroll-edge fade, the focus ring outside the rail buttons, the panel's unclipped shadow and the accessibility token swap.
// ROLE: Tests
// TALKS TO: launcher/Tests/Screens/StageTests.cs, launcher/App/App.axaml, launcher/App/App.axaml.cs, launcher/App/MainWindow.axaml, launcher/App/MainWindow.axaml.cs, launcher/App/Screens/SettingsScreen.axaml, launcher/App/Screens/SettingsScreen.axaml.cs
// EDIT HERE: OpenStage (launcher/Tests/Screens/StageTests.cs) turns motion off, so the assertions see final values; BrushColour reads a theme token.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using EEH.Launcher;
using EEH.Launcher.Screens;
using Xunit;

namespace EEH.Tests;

public sealed class StageThemeTests
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    private static Color BrushColour(string key, ThemeVariant variant)
    {
        Assert.True(Application.Current!.TryGetResource(key, variant, out object? found), $"{key} is missing for {variant}");
        return Assert.IsType<SolidColorBrush>(found).Color;
    }

    // ===== 3. RUN: what executes when this file is used =====
    [AvaloniaFact]
    public void ThemeShortcutFlipsDarkAndLight()
    {
        var window = StageTests.OpenStage();
        Assert.Equal(ThemeVariant.Dark, window.ActualThemeVariant);
        window.KeyPressQwerty(PhysicalKey.L, RawInputModifiers.Control | RawInputModifiers.Shift);
        Assert.Equal(ThemeVariant.Light, window.ActualThemeVariant);
        window.KeyPressQwerty(PhysicalKey.L, RawInputModifiers.Control | RawInputModifiers.Shift);
        Assert.Equal(ThemeVariant.Dark, window.ActualThemeVariant);
    }

    // "System" follows the Windows app mode instead of inheriting the application's Dark.
    [AvaloniaFact]
    public void SystemThemeFollowsTheWindowsAppMode()
    {
        Assert.Equal(ThemeVariant.Light, MainWindow.ThemeFor(SettingsScreen.SystemKey, PlatformThemeVariant.Light));
        Assert.Equal(ThemeVariant.Dark, MainWindow.ThemeFor(SettingsScreen.SystemKey, PlatformThemeVariant.Dark));
        Assert.Equal(ThemeVariant.Light, MainWindow.ThemeFor(SettingsScreen.LightKey, PlatformThemeVariant.Dark));
        Assert.Equal(ThemeVariant.Dark, MainWindow.ThemeFor(SettingsScreen.DarkKey, PlatformThemeVariant.Light));
        var window = StageTests.OpenStage();
        window.SetTheme(SettingsScreen.SystemKey);
        Assert.NotEqual(ThemeVariant.Default, window.RequestedThemeVariant);
    }

    // The concept's prefers-reduced-motion block drops the pressed scale.
    [AvaloniaFact]
    public void ReducedMotionDropsThePressedScale()
    {
        var window = StageTests.OpenStage();
        var home = window.NavigationRail.FindItem(StageTests.HomeKey)!;
        window.SetReducedMotion(false);
        StageTests.Press(window, home);
        Assert.NotNull(home.RenderTransform);
        window.MouseUp(default, MouseButton.Left);
        window.SetReducedMotion(true);
        StageTests.Press(window, home);
        Assert.Null(home.RenderTransform);
    }

    [AvaloniaFact]
    public void HeadFadeShowsOnlyWhileThePanelBodyIsScrolled()
    {
        var window = StageTests.OpenStage();
        StageTests.Choose(window, "health");
        StageTests.Named<TextBlock>(window, "PanelLine").Text = string.Join(" ", Enumerable.Repeat("A long placeholder line.", 400));
        Dispatcher.UIThread.RunJobs();
        var fade = StageTests.Named<Border>(window, "HeadFade");
        Assert.Equal(0, fade.Opacity);
        StageTests.Named<ScrollViewer>(window, "PanelScroll").Offset = new Vector(0, 40);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, fade.Opacity);
        StageTests.Named<ScrollViewer>(window, "PanelScroll").Offset = default;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(0, fade.Opacity);
    }

    // The concept's focus ring sits 2 px outside the button: the button must not clip it, and Fluent's square adorner must not cover it.
    [AvaloniaFact]
    public void FocusRingIsDrawnOutsideTheButtonWithoutTheFluentAdorner()
    {
        var window = StageTests.OpenStage();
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
        var window = StageTests.OpenStage();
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

    // The concept's pulse ring stops under reduced motion (the window's reduced-motion class hides it).
    [AvaloniaFact]
    public void ThePulseRingIsHiddenUnderReducedMotion()
    {
        var window = StageTests.OpenStage();
        var ring = window.HomeView.SessionCard.FindControl<Border>("PulseRing")!;
        Assert.False(ring.IsVisible);
        window.SetReducedMotion(false);
        Dispatcher.UIThread.RunJobs();
        Assert.True(ring.IsVisible);
    }
}
