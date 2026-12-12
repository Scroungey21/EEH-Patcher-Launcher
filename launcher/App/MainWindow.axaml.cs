// FILE: launcher/App/MainWindow.axaml.cs
// WHAT: The stage's behaviour: shows the art (and reloads it after extract-art), opens and closes the one panel along the same path while the art crossfades to its blurred copy, shows the Game files, Saves, Gameplay and graphics, Tools, Logs and Settings screens in it, runs patch-state in the background and hands the result to Home, Game files, Saves, Gameplay and graphics and Logs (again after every patch operation and after Home's Repair), shows the Saves screen's active profile and recovery state and the launch options' mode on Home, reads the saves again when a Play click ends (so a kept session record shows its note at once), hosts the one confirmation sheet (also the Android import's, handed to Home's Android cluster) and the toast stack and places them over the open panel, switches theme (Dark, Light, or System following Windows) and platform, honours reduced motion, and moves the frameless window.
// ROLE: Screens
// TALKS TO: launcher/App/MainWindow.axaml, launcher/App/Design/ArtLayer.axaml, launcher/App/Design/ArtLayer.axaml.cs, launcher/App/Design/DataFolderFonts.cs, launcher/App/Design/GlassSurface.cs, launcher/App/Design/IconGlyph.cs, launcher/App/Design/SegmentedControl.cs, launcher/App/Design/Sheet.axaml, launcher/App/Design/Sheet.axaml.cs, launcher/App/Design/Toast.cs, launcher/App/Design/NavRail.axaml, launcher/App/Design/NavRail.axaml.cs, launcher/App/Design/Spring.cs, launcher/App/App.axaml, launcher/App/App.axaml.cs, launcher/App/Screens/HomeScreen.axaml, launcher/App/Screens/HomeScreen.axaml.cs, launcher/App/Screens/GameFilesScreen.axaml, launcher/App/Screens/GameFilesScreen.axaml.cs, launcher/App/Screens/LogsScreen.axaml, launcher/App/Screens/LogsScreen.axaml.cs, launcher/App/Screens/SavesScreen.axaml, launcher/App/Screens/SavesScreen.axaml.cs, launcher/App/Screens/GameplayScreen.axaml, launcher/App/Screens/GameplayScreen.axaml.cs, launcher/App/Screens/GameplayWording.cs, launcher/App/Screens/SettingsScreen.axaml, launcher/App/Screens/SettingsScreen.axaml.cs, launcher/App/Screens/ToolsScreen.axaml, launcher/App/Screens/ToolsScreen.axaml.cs, launcher/Core/Actions/InstallActions.cs, launcher/Core/Actions/PatchActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ArtAssets.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/Install.cs
// WHY LONG: the stage owns the panel's motion, its geometry, the overlays placed over it and the frameless window's state as one thing; splitting them would pass the panel's state between files.
// EDIT HERE: the panel motion values (the concept's setPanel) and the placeholder lines of the screens not built yet are in SETUP; a new screen is hosted in FillPanel; Ctrl+Shift+L flips Dark and Light for the demo.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using EEH.Core.Actions;
using EEH.Core.Shapes;
using EEH.Launcher.Design;
using EEH.Launcher.Screens;

namespace EEH.Launcher;

public partial class MainWindow : Window
{
    private const string SettingsKey = "settings";
    private const string TuningKey = "tuning";
    private const string AndroidKey = "android";
    private const string ReducedMotionClass = "reduced-motion";
    private const double PanelLift = -18;
    private const double PanelShrink = 0.97;
    private const double HiddenBelow = 0.01;
    private const double PrepareOpacity = 0.004;
    private const double BodyEnterOpacity = 0.3;
    private const double PanelTitleLineHeight = 1.1;
    private const string FilesKey = "files";
    private const string LogsKey = "logs";
    private const string SavesKey = "saves";
    private const string ToolsKey = "tools";
    private static readonly Dictionary<string, string> ScreenLines = new()
    {
        ["mods"] = "Mods will install, order and apply mods. Not built yet.",
        ["health"] = "Health will show the restoration score and the open issues. Not built yet.",
    };

    private readonly Spring panel;
    private readonly Spring blur;
    private readonly Spring home;
    private readonly Spring body;
    private readonly Spring headFade;
    private readonly ScaleTransform panelScale;
    private readonly TranslateTransform panelShift;
    private string screen = NavRail.HomeKey;
    private string themeChoice = SettingsScreen.DarkKey;
    private int inspectionGeneration;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public MainWindow() : this(ArtAssets.None(string.Empty))
    {
    }

    public MainWindow(ArtAssets art)
    {
        InitializeComponent();
        GlassSurface.SetBackdrop(this, Art);
        ArtProblems = Art.Load(art);
        ShowSprites();
        var group = (TransformGroup)ScreenPanel.RenderTransform!;
        panelScale = (ScaleTransform)group.Children[0];
        panelShift = (TranslateTransform)group.Children[1];
        panel = new Spring(ScreenPanel, 0, ApplyPanel);
        blur = new Spring(Art.BlurredLayer, 0, opacity => Art.BlurredLayer.Opacity = opacity);
        home = new Spring(Home, 1, ApplyHome);
        body = new Spring(PanelBody, 1, progress => PanelBody.Opacity = BodyEnterOpacity + progress * (1 - BodyEnterOpacity));
        headFade = new Spring(HeadFade, 0, opacity => HeadFade.Opacity = opacity);
        ApplyPanel(0);
        FillSwitches();
        WireEvents();
    }

    public IReadOnlyList<string> ArtProblems { get; }

    public bool IsPanelOpen => screen != NavRail.HomeKey;

    public string CurrentScreen => screen;

    public NavRail NavigationRail => Rail;

    public Control PanelHost => ScreenPanel;

    public HomeScreen HomeView => Home;

    public GameFilesScreen GameFilesView => GameFiles;

    public LogsScreen LogsView => Logs;

    public SavesScreen SavesView => Saves;

    public GameplayScreen GameplayView => Gameplay;

    public SettingsScreen SettingsView => Settings;

    public ToolsScreen ToolsView => Tools;

    public Sheet ConfirmationSheet => ConfirmSheet;

    public Toast ToastStack => Toasts;

    // The concept's applyTheme: "system" follows the Windows app mode (light or dark), anything else but "light" is dark.
    public static ThemeVariant ThemeFor(string key, PlatformThemeVariant system) => key switch
    {
        SettingsScreen.LightKey => ThemeVariant.Light,
        SettingsScreen.SystemKey => system == PlatformThemeVariant.Light ? ThemeVariant.Light : ThemeVariant.Dark,
        _ => ThemeVariant.Dark,
    };

    // The concept's show(): selects the item, then opens the panel for any screen but Home, or closes it for Home.
    public void ShowScreen(string key)
    {
        if (Rail.FindItem(key) is null)
        {
            return;
        }
        bool wasOpen = IsPanelOpen;
        screen = key;
        Rail.Select(key);
        bool open = key != NavRail.HomeKey;
        if (open)
        {
            FillPanel(key, wasOpen);
        }
        ScreenPanel.IsEnabled = open;
        Home.IsEnabled = !open;
        PlaceOverlays();
        panel.To(open ? 1 : 0);
        blur.To(open ? 1 : 0);
        home.To(open ? 0 : 1);
    }

    // New art after extract-art: the art layer, the glass behind it, the rail portrait and the Play and close sprites follow; returns one sentence per picture that failed.
    // The title's line height is re-fitted, because Lithos may have arrived with the art.
    public IReadOnlyList<string> ReloadArt(ArtAssets art)
    {
        IReadOnlyList<string> problems = Art.Load(art);
        ShowSprites();
        FitToWindow();
        return problems;
    }

    // "dark", "light" or "system"; the theme changes panels and glass, Home keeps the art. "System" is re-applied when Windows changes its app mode.
    public void SetTheme(string key)
    {
        themeChoice = key;
        RequestedThemeVariant = ThemeFor(key, Application.Current?.PlatformSettings?.GetColorValues().ThemeVariant ?? PlatformThemeVariant.Dark);
        Settings.ShowTheme(key);
    }

    // The Windows "Animation effects" setting: every spring under the window jumps, and the pressed scale is dropped (the reduced-motion style in launcher/App/App.axaml).
    public void SetReducedMotion(bool reduced)
    {
        Spring.SetReducedMotion(this, reduced);
        Classes.Set(ReducedMotionClass, reduced);
    }

    private void FillPanel(string key, bool wasOpen)
    {
        PanelTitle.Text = Rail.NameOf(key);
        PanelLine.Text = ScreenLines.GetValueOrDefault(key, string.Empty);
        PanelLine.IsVisible = ScreenLines.ContainsKey(key);
        Gameplay.IsVisible = key == TuningKey;
        Settings.IsVisible = key == SettingsKey;
        GameFiles.IsVisible = key == FilesKey;
        Logs.IsVisible = key == LogsKey;
        Saves.IsVisible = key == SavesKey;
        Tools.IsVisible = key == ToolsKey;
        _ = key switch { LogsKey => Logs.RefreshAsync(), SavesKey => Saves.RefreshAsync(), TuningKey => Gameplay.RefreshAsync(), SettingsKey => Settings.RefreshAsync(), ToolsKey => Tools.RefreshAsync(), _ => Task.CompletedTask };
        PanelScroll.Offset = default;
        if (wasOpen)
        {
            body.Jump(0);
            body.To(1);
        }
    }

    // The concept's setPanel: opacity, translateY(-18 to 0) and scale(.97 to 1) from the top-left origin; hidden once fully closed.
    private void ApplyPanel(double progress)
    {
        ScreenPanel.Opacity = progress;
        panelShift.Y = (1 - progress) * PanelLift;
        panelScale.ScaleX = PanelShrink + progress * (1 - PanelShrink);
        panelScale.ScaleY = panelScale.ScaleX;
        ScreenPanel.IsVisible = progress >= HiddenBelow || IsPanelOpen;
    }

    private void ApplyHome(double opacity)
    {
        Home.Opacity = opacity;
        Home.IsVisible = opacity >= HiddenBelow || !IsPanelOpen;
    }

    // The first open used to spend about 0.1 s on the first layout and render inside one animation frame, so the panel jumped to about
    // 0.6 open. For two frames after Opened the panel, the blurred layer and Home are drawn one imperceptible opacity step (0.004) away
    // from their resting value (at exactly 0 the panel apparently is not drawn), with no input on the panel; that moves the cost to start-up.
    private void PrepareFirstOpen()
    {
        if (IsPanelOpen)
        {
            return;
        }
        FillPanel(SettingsKey, wasOpen: false);
        ScreenPanel.IsHitTestVisible = false;
        ScreenPanel.IsVisible = true;
        ScreenPanel.Opacity = PrepareOpacity;
        Art.BlurredLayer.Opacity = PrepareOpacity;
        Home.Opacity = 1 - PrepareOpacity;
        RequestAnimationFrame(_ => RequestAnimationFrame(_ =>
        {
            ScreenPanel.IsHitTestVisible = true;
            ApplyPanel(panel.Value);
            Art.BlurredLayer.Opacity = blur.Value;
            ApplyHome(home.Value);
        }));
    }

    private void ShowSprites()
    {
        Rail.SetHomePortrait(Art.HeroWarrior);
        Saves.SetPortraits(Art.HeroPortraits);
        Home.ShowSprites(Art.PlayButton);
        CloseSprite.Source = Art.CloseButton;
        CloseSprite.IsVisible = Art.CloseButton is not null;
        CloseFallback.IsVisible = Art.CloseButton is null;
        CloseGlyph.IsVisible = Art.CloseButton is null;
    }

    private void FillSwitches()
    {
        PlatformSwitch.AddSegment("windows", "Windows", this.FindResource("IconDesktop") as Geometry);
        PlatformSwitch.AddSegment(AndroidKey, "Android", this.FindResource("IconPhone") as Geometry);
    }

    private void WireEvents()
    {
        Rail.ItemChosen += (_, key) => ShowScreen(key);
        PanelClose.Click += (_, _) => ShowScreen(NavRail.HomeKey);
        Home.LaunchOptionsChosen += (_, _) => ShowScreen(TuningKey);
        Home.PatchChipChosen += (_, _) => ShowScreen(FilesKey);
        Home.ProfileChipChosen += (_, _) => ShowScreen(SavesKey);
        Home.SessionEnded += async (_, _) => await Saves.RefreshAsync();
        Home.PatchRepaired += async (_, folder) => await RefreshInspectionAsync(folder, afterOperation: true);
        (Home.ConfirmAction, Home.DismissAction, Home.ToastAction) = (ConfirmSheet.AskAsync, ConfirmSheet.Dismiss, Toasts.Show);
        Home.AndroidSection.ImportSheet = ConfirmSheet;
        Gameplay.OptionsChanged += (_, options) => Home.ShowMode(options is null ? null : GameplayWording.ModeWords(options.Mode));
        Saves.SavesChanged += (_, _) => Home.ShowSaves(Saves.ActiveProfile?.Name, Saves.ActivePortrait, Saves.IsRecoveryPending, Saves.IsGameStillRunning);
        (Saves.ConfirmAction, Saves.AskNameAction, Saves.ToastAction) = (ConfirmSheet.AskAsync, ConfirmSheet.AskNameAsync, Toasts.Show);
        GameFiles.InstallChanged += async (_, install) => await RefreshInspectionAsync(install.Folder);
        GameFiles.PatchChanged += async (_, folder) => await RefreshInspectionAsync(folder, afterOperation: true);
        (GameFiles.PatchSection.ConfirmAction, GameFiles.PatchSection.ToastAction) = (ConfirmSheet.AskAsync, Toasts.Show);
        Settings.ThemeChosen += (_, key) => SetTheme(key);
        PlatformSwitch.SelectionChanged += (_, key) => SetPlatform(key);
        PanelScroll.ScrollChanged += (_, _) => headFade.To(PanelScroll.Offset.Y > 0 ? 1 : 0);
        WireWindowFrame();
        if (Application.Current?.PlatformSettings is IPlatformSettings settings)
        {
            settings.ColorValuesChanged += (_, _) => FollowSystemTheme();
        }
    }

    // SPLIT: the frameless window's own controls (minimise, maximise, close, drag, resize, first open), apart from the screens' wiring above.
    private void WireWindowFrame()
    {
        MinimizeButton.Click += (_, _) => WindowState = WindowState.Minimized;
        MaximizeButton.Click += (_, _) => ToggleMaximized();
        QuitButton.Click += (_, _) => Close();
        TopBar.PointerPressed += OnTopBarPressed;
        Stage.SizeChanged += (_, _) => FitToWindow();
        Opened += (_, _) => PrepareFirstOpen();
    }

    private void FollowSystemTheme()
    {
        if (themeChoice == SettingsScreen.SystemKey)
        {
            SetTheme(SettingsScreen.SystemKey);
        }
    }

    private void SetPlatform(string key)
    {
        Home.SetPlatform(key == AndroidKey);
        ShowScreen(NavRail.HomeKey);
    }

    // The centred panel's width; Home fits its title to the width.
    private void FitToWindow()
    {
        double edge = this.FindResource("Edge") is double found ? found : 28;
        double width = Stage.Bounds.Width;
        ScreenPanel.Width = PanelWidthFor(width, edge, Resource("PanelWidth", 1080), Resource("PanelWidthShare", 0.72), Resource("PanelWidthMax", 1440));
        PlaceOverlays();
        Home.FitTitle(width);
        // The panel title's tight line height (1.1) suits Lithos only; the system font's taller glyphs would be cut at the bottom.
        PanelTitle.LineHeight = DataFolderFonts.IsInUse(PanelTitle.FontFamily) ? PanelTitle.FontSize * PanelTitleLineHeight : double.NaN;
    }

    // Width of the centred panel for a stage this wide: the share of the stage, at least the concept's base width and at most the cap,
    // and never closer than the edge to either side. Public so a test can check it without a window.
    public static double PanelWidthFor(double stageWidth, double edge, double baseWidth, double share, double cap) =>
        Math.Max(0, Math.Min(stageWidth - 2 * edge, Math.Clamp(stageWidth * share, baseWidth, Math.Max(baseWidth, cap))));

    private double Resource(string key, double fallback) => this.FindResource(key) is double found ? found : fallback;

    // The concept's sheet and toasts over an open panel: the sheet centred on the panel, the toasts inside its bottom edge; over Home, on the window.
    // The panel is centred, so the space at its left equals the space at its right.
    private void PlaceOverlays()
    {
        double edge = Resource("Edge", 28);
        double top = Resource("PanelTop", 112);
        double side = Math.Max(0, (Stage.Bounds.Width - (double.IsNaN(ScreenPanel.Width) ? 0 : ScreenPanel.Width)) / 2);
        ConfirmSheet.SetArea(IsPanelOpen ? new Thickness(side, top, side, edge) : default);
        Toasts.HorizontalAlignment = HorizontalAlignment.Stretch;
        Toasts.Margin = IsPanelOpen ? new Thickness(side, 0, side, edge + 16) : new Thickness(0, 0, 0, 24);
    }

    // A maximised frameless window reaches past the screen by the system's frame (OffScreenMargin); the stage stays inside the screen,
    // and the Maximize button turns into Restore.
    private void FitToWindowState()
    {
        bool maximized = WindowState == WindowState.Maximized;
        Stage.Margin = maximized ? OffScreenMargin : default;
        MaximizeGlyph.Data = this.FindResource(maximized ? "IconRestore" : "IconMaximize") as Geometry;
        AutomationProperties.SetName(MaximizeButton, maximized ? "Restore" : "Maximize");
    }

    private void ToggleMaximized() => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    // The result of PatchActions.GetPatchState (install and patch, or the detect failure) goes to Home, Game files, Logs and Saves (its integrity rows).
    public void ShowInspection(ActionResult inspection)
    {
        Home.ShowStatus(inspection);
        GameFiles.Show(inspection);
        var install = inspection.Ok ? inspection.Data?.GetValueOrDefault(InstallActions.InstallKey) as Install : null;
        Logs.Show(install?.Folder);
        Saves.InstallFolder = install?.Folder;
        Gameplay.InstallFolder = install?.Folder;
    }

    // Reads patch-state; a test replaces it with a stub. Runs on a worker thread.
    public Func<string?, ActionResult> ReadPatchStateAction { get; set; } = ReadPatchState;

    // Runs patch-state off the UI thread: at start with no folder (last used folder, then Steam), after Change with the chosen one, after a patch
    // operation with its install (afterOperation: the screens keep what they show until the new state arrives, and art is never extracted). Only the
    // newest request is shown: the slow start-up search that finishes after a Change is dropped. Called by launcher/App/App.axaml.cs under the desktop
    // lifetime only, so headless tests never read the registry or Steam.
    public async Task RefreshInspectionAsync(string? folder, bool afterOperation = false)
    {
        int mine = ++inspectionGeneration;
        if (!afterOperation)
        {
            Home.ShowStatus(null);
            GameFiles.Show(null);
        }
        Func<string?, ActionResult> read = ReadPatchStateAction;
        ActionResult inspection = await Task.Run(() => read(folder));
        if (mine != inspectionGeneration)
        {
            return;
        }
        ShowInspection(inspection);
        if (folder is not null && inspection.Ok && !afterOperation)
        {
            (Application.Current as App)?.ExtractArtWhenMissing();
        }
    }

    private static ActionResult ReadPatchState(string? folder)
    {
        try
        {
            return PatchActions.GetPatchState(folder);
        }
        catch (Exception problem)
        {
            return ActionResult.Failure(ErrorCode.Internal, $"The game files could not be read: {problem.Message}");
        }
    }

    private void OnTopBarPressed(object? sender, PointerPressedEventArgs arguments)
    {
        bool onEmptyBar = ReferenceEquals(arguments.Source, TopBar);
        if (!onEmptyBar || !arguments.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }
        if (arguments.ClickCount == 2)
        {
            ToggleMaximized();
            return;
        }
        BeginMoveDrag(arguments);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // Escape answers an open sheet with Cancel, else closes the open panel (the concept's keydown); Ctrl+Shift+L flips Dark and Light (demo only, until Settings is built).
    protected override void OnKeyDown(KeyEventArgs arguments)
    {
        bool themeShortcut = arguments.Key == Key.L && arguments.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Shift);
        if (arguments.Key == Key.Escape && ConfirmSheet.IsOpen)
        {
            ConfirmSheet.Dismiss();
            arguments.Handled = true;
        }
        else if (arguments.Key == Key.Escape && IsPanelOpen)
        {
            ShowScreen(NavRail.HomeKey);
            arguments.Handled = true;
        }
        else if (themeShortcut)
        {
            SetTheme(ActualThemeVariant == ThemeVariant.Light ? SettingsScreen.DarkKey : SettingsScreen.LightKey);
            arguments.Handled = true;
        }
        base.OnKeyDown(arguments);
    }

    // Maximising, restoring or a new system frame size keeps the stage inside the screen and the Maximize button's icon current.
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == WindowStateProperty || change.Property == OffScreenMarginProperty)
        {
            FitToWindowState();
        }
    }
}
