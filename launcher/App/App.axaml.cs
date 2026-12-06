// FILE: launcher/App/App.axaml.cs
// WHAT: Starts the stage: reads the art and Lithos through the Appearance actions, registers the display font, opens the window, and applies the Windows motion, transparency and contrast settings (read at start and again on change).
// ROLE: Screens
// TALKS TO: launcher/App/App.axaml, launcher/App/MainWindow.axaml, launcher/App/MainWindow.axaml.cs, launcher/App/Design/DataFolderFonts.cs, launcher/App/Design/Spring.cs, launcher/Core/Actions/AppearanceActions.cs, launcher/Core/Shapes/ArtAssets.cs, launcher/Core/Shapes/SystemAppearance.cs
// EDIT HERE: which tokens the accessibility settings replace is the two lists in SETUP (the concept's @media blocks).

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using EEH.Core.Actions;
using EEH.Core.Shapes;
using EEH.Launcher.Design;

namespace EEH.Launcher;

public partial class App : Application
{
    private const string DisplayFontKey = "FontDisplay";
    private const string BrushSuffix = "Brush";
    private static readonly TimeSpan FrameSample = TimeSpan.FromSeconds(2);
    private static readonly string[] ReducedTransparencyTokens = ["Glass", "GlassStrong"];
    private static readonly string[] HighContrastTokens = ["Line", "Text3", "Glass", "GlassStrong", "GlassEdge"];

    private MainWindow? stage;
    private string lastAppearance = string.Empty;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    // Replaces the glass, line and text-3 brushes with their reduced-transparency or high-contrast values, per theme (the concept's @media blocks; contrast wins, as it comes later there).
    public void ApplyAccessibilityTokens(bool reducedTransparency, bool highContrast)
    {
        foreach (var variant in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            var overrides = new ResourceDictionary();
            if (reducedTransparency)
            {
                CopyTokens(overrides, ReducedTransparencyTokens, "ReducedTransparency", variant);
            }
            if (highContrast)
            {
                CopyTokens(overrides, HighContrastTokens, "HighContrast", variant);
            }
            Resources.ThemeDictionaries[variant] = overrides;
        }
    }

    private void CopyTokens(ResourceDictionary overrides, IEnumerable<string> names, string suffix, ThemeVariant variant)
    {
        foreach (string name in names)
        {
            if (this.TryGetResource(name + suffix + BrushSuffix, variant, out object? brush))
            {
                overrides[name + BrushSuffix] = brush;
            }
        }
    }

    private MainWindow StartStage()
    {
        var art = (ArtAssets)AppearanceActions.ReadArt().Data![AppearanceActions.ArtKey]!;
        RegisterDisplayFont(art.Lithos);
        stage = new MainWindow(art);
        foreach (string problem in stage.ArtProblems)
        {
            AppearanceActions.RecordObservation(problem);
        }
        stage.Opened += (_, _) => Spring.MeasureFrames(stage, FrameSample, RecordFrames);
        ApplySystemAppearance();
        stage.Activated += (_, _) => ApplySystemAppearance();
        if (PlatformSettings is not null)
        {
            PlatformSettings.ColorValuesChanged += (_, _) => ApplySystemAppearance();
        }
        return stage;
    }

    private void RegisterDisplayFont(byte[]? lithos)
    {
        string? family = DataFolderFonts.Register(lithos, out string report);
        AppearanceActions.RecordObservation(report);
        if (family is not null)
        {
            Resources[DisplayFontKey] = FontFamily.Parse(family);
        }
    }

    // Frame-timing spike: the measured RequestAnimationFrame interval goes to launcher.log once, about two seconds after the window opens.
    private static void RecordFrames(IReadOnlyList<double> intervals)
    {
        if (intervals.Count == 0)
        {
            AppearanceActions.RecordObservation("App.RecordFrames: no RequestAnimationFrame callback arrived");
            return;
        }
        var sorted = intervals.Order().ToList();
        double median = sorted[sorted.Count / 2];
        AppearanceActions.RecordObservation(
            $"App.RecordFrames: {sorted.Count} RequestAnimationFrame intervals over {FrameSample.TotalSeconds:F0} s: median {median:F2} ms ({1000 / median:F1} per second), mean {sorted.Average():F2} ms, min {sorted[0]:F2} ms, max {sorted[^1]:F2} ms");
    }

    // Read at start, when the window is activated and when Windows reports a colour change; logged only when something changed.
    private void ApplySystemAppearance()
    {
        var appearance = (SystemAppearance)AppearanceActions.ReadSystemAppearance().Data![AppearanceActions.AppearanceKey]!;
        // Contrast is read here, in the stage, not in a Core connection: Core has no Avalonia reference (a logged deviation from BUILD_PROMPT 9).
        var contrast = PlatformSettings?.GetColorValues().ContrastPreference ?? ColorContrastPreference.NoPreference;
        bool highContrast = contrast == ColorContrastPreference.High;
        stage?.SetReducedMotion(appearance.ReducedMotion);
        ApplyAccessibilityTokens(appearance.ReducedTransparency, highContrast);
        string summary = $"App.ApplySystemAppearance: reduced motion {appearance.ReducedMotion}, reduced transparency {appearance.ReducedTransparency}, contrast preference {contrast} (Avalonia PlatformSettings.GetColorValues)";
        if (summary != lastAppearance)
        {
            lastAppearance = summary;
            AppearanceActions.RecordObservation(summary);
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // Headless tests have no desktop lifetime, so they never read the data folder or the system settings.
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = StartStage();
        }
        base.OnFrameworkInitializationCompleted();
    }
}
