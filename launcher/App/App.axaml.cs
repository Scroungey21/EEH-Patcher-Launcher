// FILE: launcher/App/App.axaml.cs
// WHAT: Starts the stage: reads the art and Lithos through the Appearance actions, registers the display font, prepares the profile store (Phase 5: adoption of "Main", profiles from before Phase 5 given every switch on, the bundled Faithful profile seeded once), opens the window, asks it to read the patch state, the saves (profiles, backups and the crash-recovery report: report only, nothing is restored), the settings, the imported Android builds and (Phase 6) the cached mod repository lists with the start-up check the user may have switched on, allows the optional ReShade add-on's daily update check (only for a ReShade the launcher installed, with its switch on), once it is open, brings it to the front after a game session when "Return to launcher when the game closes" is on and when a second start of the launcher asks, runs extract-art in the background when the art folder is incomplete (then reloads the art), and applies the Windows motion, transparency and contrast settings (read at start and again on change).
// ROLE: Screens
// TALKS TO: launcher/App/App.axaml, launcher/App/MainWindow.axaml, launcher/App/MainWindow.axaml.cs, launcher/App/Design/DataFolderFonts.cs, launcher/App/Design/Spring.cs, launcher/Core/Actions/AppearanceActions.cs, launcher/Core/Actions/InstanceActions.cs, launcher/Core/Actions/ProfilesActions.cs, launcher/Core/Actions/ToolsActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ArtAssets.cs, launcher/Core/Shapes/ArtExtraction.cs, launcher/Core/Shapes/ExtractArtArguments.cs, launcher/Core/Shapes/SystemAppearance.cs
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
    private bool lithosRegistered;
    private bool extracting;

    // True once Settings started the updater and closed the app (launcher/App/Program.cs then starts no second one at exit).
    public bool UpdaterStarted { get; private set; }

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
        // Phase 5: before any screen reads the profiles (their reads adopt "Main" too), so the once-only Faithful seed follows adoption at this start.
        ProfilesActions.PrepareStore();
        stage = new MainWindow(art);
        foreach (string problem in stage.ArtProblems)
        {
            AppearanceActions.RecordObservation(problem);
        }
        stage.Opened += (_, _) => Spring.MeasureFrames(stage, FrameSample, RecordFrames);
        stage.Opened += (_, _) => ExtractArtWhenMissing();
        stage.Opened += async (_, _) => await stage.RefreshInspectionAsync(null);
        stage.Opened += async (_, _) => await stage.SavesView.RefreshAsync();
        stage.Opened += async (_, _) => await stage.SettingsView.RefreshAsync();
        // Phase 6: the cached repository lists, and the one unprompted check only when "Check mod repositories automatically" is on (off by default).
        stage.Opened += async (_, _) => await stage.ModsView.CheckAtStartAsync();
        // 2026-12-13: the optional ReShade add-on's daily update check, once, the first time the install is known; it contacts reshade.me and GitHub
        // only when the launcher installed that ReShade and "Check for ReShade updates" is on (it never touches a ReShade the user installed).
        stage.GameplayView.ReshadeSection.CheckAtStartEnabled = true;
        WireLauncherUpdates(stage);
        stage.Opened += async (_, _) => await stage.HomeView.AndroidSection.LoadAsync();
        stage.HomeView.SessionEnded += (_, result) => ReturnAfterSession(result);
        ApplySystemAppearance();
        stage.Activated += (_, _) => ApplySystemAppearance();
        if (PlatformSettings is not null)
        {
            PlatformSettings.ColorValuesChanged += (_, _) => ApplySystemAppearance();
        }
        return stage;
    }

    // 2026-12-13: the launcher's own daily update check (GitHub's release list of this project, at most once a day, only while "Check for launcher
    // updates" is on; with "Install launcher updates automatically" on it also stages a newer release); after Download and restart or Go back started
    // the updater, the app closes so the updater can swap its files.
    private void WireLauncherUpdates(MainWindow window)
    {
        window.SettingsView.UpdateSection.CheckAtStartEnabled = true;
        window.SettingsView.UpdateSection.CloseAction = () =>
        {
            UpdaterStarted = true;
            (ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown();
        };
    }

    private void RegisterDisplayFont(byte[]? lithos)
    {
        string? family = DataFolderFonts.Register(lithos, out string report);
        AppearanceActions.RecordObservation(report);
        if (family is not null)
        {
            Resources[DisplayFontKey] = FontFamily.Parse(family);
            lithosRegistered = true;
        }
    }

    // First start (BUILD_PROMPT 4.4): when the art folder lacks any expected file, extract-art runs in the background (it fails with INSTALL_NOT_FOUND when no install is known)
    // while the stage keeps its fallbacks, then the stage reloads the new art. Also callable after the user picks the game folder.
    public async void ExtractArtWhenMissing()
    {
        var missing = (IReadOnlyList<string>)ToolsActions.MissingArt().Data![ToolsActions.MissingKey]!;
        if (missing.Count == 0 || extracting)
        {
            return;
        }
        extracting = true;
        AppearanceActions.RecordObservation($"App.ExtractArtWhenMissing: the art folder lacks {string.Join(", ", missing)}; running extract-art in the background");
        (string outcome, ArtAssets? art) = await Task.Run(ExtractAndReadArt);
        extracting = false;
        AppearanceActions.RecordObservation($"App.ExtractArtWhenMissing: {outcome}");
        if (art is not null)
        {
            ReloadArt(art);
        }
    }

    // Runs on a worker thread: the same extract-art the CLI runs, with no arguments (it detects the install: last used folder, then Steam; INSTALL_NOT_FOUND
    // when there is none), then reads the new art. Never throws.
    private static (string Outcome, ArtAssets? Art) ExtractAndReadArt()
    {
        try
        {
            ActionResult extracted = ToolsActions.ExtractArt(new ExtractArtArguments(), null);
            if (!extracted.Ok)
            {
                return ($"extract-art failed with {extracted.Error!.Code}: {extracted.Error.Message}; the fallbacks stay", null);
            }
            var written = (ArtExtraction)extracted.Data![ToolsActions.ArtKey]!;
            return ($"extract-art wrote the art into {written.ArtFolder}; reloading it", (ArtAssets)AppearanceActions.ReadArt().Data![AppearanceActions.ArtKey]!);
        }
        catch (Exception problem)
        {
            return ($"extract-art stopped with {problem.GetType().Name}: {problem.Message}; the fallbacks stay", null);
        }
    }

    // Shows the new art on the stage; Lithos is registered only if it was not at start (a second registration of the same collection is never tried).
    private void ReloadArt(ArtAssets art)
    {
        if (!lithosRegistered)
        {
            RegisterDisplayFont(art.Lithos);
        }
        foreach (string problem in stage?.ReloadArt(art) ?? [])
        {
            AppearanceActions.RecordObservation(problem);
        }
    }

    // BUILD_PROMPT 5.1 and 5.9: after a game session (not a refusal), the window comes back when "Return to launcher when the game closes" is on.
    private void ReturnAfterSession(ActionResult result)
    {
        if (result.Ok && stage?.SettingsView.ReturnToLauncher == true)
        {
            BringStageForward();
        }
    }

    // Shows, restores and activates the stage, then asks Windows for the foreground (its own window only; Windows may refuse and flash the
    // taskbar button instead, which the connection logs). Also what a second start of the launcher asks for (launcher/App/Program.cs).
    public void BringStageForward()
    {
        if (stage is null)
        {
            return;
        }
        stage.Show();
        if (stage.WindowState == WindowState.Minimized)
        {
            stage.WindowState = WindowState.Normal;
        }
        stage.Activate();
        if (stage.TryGetPlatformHandle() is { } handle)
        {
            InstanceActions.BringToFront(handle.Handle);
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
