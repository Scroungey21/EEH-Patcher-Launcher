// FILE: launcher/App/MainWindow.axaml.cs
// WHAT: The stage's behaviour: shows the art, opens and closes the one panel along the same path while the art crossfades to its blurred copy, switches theme (Dark, Light, or System following Windows) and platform, honours reduced motion, and moves the frameless window.
// ROLE: Screens
// TALKS TO: launcher/App/MainWindow.axaml, launcher/App/Design/ArtLayer.axaml, launcher/App/Design/ArtLayer.axaml.cs, launcher/App/Design/DataFolderFonts.cs, launcher/App/Design/GlassSurface.cs, launcher/App/Design/IconGlyph.cs, launcher/App/Design/SegmentedControl.cs, launcher/App/Design/NavRail.axaml, launcher/App/Design/NavRail.axaml.cs, launcher/App/Design/Spring.cs, launcher/Core/Shapes/ArtAssets.cs
// EDIT HERE: the panel motion values (the concept's setPanel) and the placeholder lines are in SETUP; Ctrl+Shift+L flips Dark and Light for the demo.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using EEH.Core.Shapes;
using EEH.Launcher.Design;

namespace EEH.Launcher;

public partial class MainWindow : Window
{
    public const string DarkKey = "dark";
    public const string LightKey = "light";
    public const string SystemKey = "system";
    private const string SettingsKey = "settings";
    private const string TuningKey = "tuning";
    private const string AndroidKey = "android";
    private const string ReducedMotionClass = "reduced-motion";
    private const double PanelLift = -18;
    private const double PanelShrink = 0.97;
    private const double HiddenBelow = 0.01;
    private const double PrepareOpacity = 0.004;
    private const double BodyEnterOpacity = 0.3;
    private const double TitleViewportShare = 0.054;
    private const double TitleMinimum = 40;
    private const double TitleMaximum = 73.6;
    private const double TitleLineHeight = 0.92;
    private const double PanelTitleLineHeight = 1.1;
    private const string WindowsLine = "Preview build: the window, the rail and the panels are here. Play is connected in a later phase.";
    private const string AndroidLine = "Waiting for the Android build. Choose its APK so it can be inspected, patched and tested. Windows keeps working meanwhile.";
    private static readonly Dictionary<string, string> ScreenLines = new()
    {
        ["files"] = "Game files will find the install, check its files and manage the offline patch. Not built yet.",
        ["saves"] = "Saves will back up, restore and reset saves and manage profiles. Not built yet.",
        ["mods"] = "Mods will install, order and apply mods. Not built yet.",
        [TuningKey] = "Gameplay and graphics will hold the mode, the gameplay changes and the display options. Not built yet.",
        ["tools"] = "Tools will extract game assets and report the SDKs. Not built yet.",
        ["health"] = "Health will show the restoration score and the open issues. Not built yet.",
        ["logs"] = "Logs will show the game, launcher and patcher logs. Not built yet.",
        [SettingsKey] = "Appearance changes the panels and the glass; Home always shows the art. The other settings are not built yet.",
    };

    private readonly Spring panel;
    private readonly Spring blur;
    private readonly Spring home;
    private readonly Spring body;
    private readonly Spring headFade;
    private readonly ScaleTransform panelScale;
    private readonly TranslateTransform panelShift;
    private string screen = NavRail.HomeKey;
    private string themeChoice = DarkKey;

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
        HomeLine.Text = WindowsLine;
    }

    public IReadOnlyList<string> ArtProblems { get; }

    public bool IsPanelOpen => screen != NavRail.HomeKey;

    public string CurrentScreen => screen;

    public NavRail NavigationRail => Rail;

    public Control PanelHost => ScreenPanel;

    // The concept's applyTheme: "system" follows the Windows app mode (light or dark), anything else but "light" is dark.
    public static ThemeVariant ThemeFor(string key, PlatformThemeVariant system) => key switch
    {
        LightKey => ThemeVariant.Light,
        SystemKey => system == PlatformThemeVariant.Light ? ThemeVariant.Light : ThemeVariant.Dark,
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
        panel.To(open ? 1 : 0);
        blur.To(open ? 1 : 0);
        home.To(open ? 0 : 1);
    }

    // "dark", "light" or "system"; the theme changes panels and glass, Home keeps the art. "System" is re-applied when Windows changes its app mode.
    public void SetTheme(string key)
    {
        themeChoice = key;
        RequestedThemeVariant = ThemeFor(key, Application.Current?.PlatformSettings?.GetColorValues().ThemeVariant ?? PlatformThemeVariant.Dark);
        if (ThemeSwitch.SelectedKey != key)
        {
            ThemeSwitch.Choose(key);
        }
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
        AppearanceRow.IsVisible = key == SettingsKey;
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
        PlaySprite.Source = Art.PlayButton;
        PlaySprite.IsVisible = Art.PlayButton is not null;
        PlayFallback.IsVisible = Art.PlayButton is null;
        CloseSprite.Source = Art.CloseButton;
        CloseSprite.IsVisible = Art.CloseButton is not null;
        CloseFallback.IsVisible = Art.CloseButton is null;
        CloseGlyph.IsVisible = Art.CloseButton is null;
    }

    private void FillSwitches()
    {
        PlatformSwitch.AddSegment("windows", "Windows", this.FindResource("IconDesktop") as Geometry);
        PlatformSwitch.AddSegment(AndroidKey, "Android", this.FindResource("IconPhone") as Geometry);
        ThemeSwitch.AddSegment(DarkKey, "Dark", null);
        ThemeSwitch.AddSegment(LightKey, "Light", null);
        ThemeSwitch.AddSegment(SystemKey, "System", null);
    }

    private void WireEvents()
    {
        Rail.ItemChosen += (_, key) => ShowScreen(key);
        PanelClose.Click += (_, _) => ShowScreen(NavRail.HomeKey);
        LaunchOptionsButton.Click += (_, _) => ShowScreen(TuningKey);
        MinimizeButton.Click += (_, _) => WindowState = WindowState.Minimized;
        QuitButton.Click += (_, _) => Close();
        ThemeSwitch.SelectionChanged += (_, key) => SetTheme(key);
        PlatformSwitch.SelectionChanged += (_, key) => SetPlatform(key);
        PanelScroll.ScrollChanged += (_, _) => headFade.To(PanelScroll.Offset.Y > 0 ? 1 : 0);
        TopBar.PointerPressed += OnTopBarPressed;
        Stage.SizeChanged += (_, _) => FitToWindow();
        Opened += (_, _) => PrepareFirstOpen();
        if (Application.Current?.PlatformSettings is IPlatformSettings settings)
        {
            settings.ColorValuesChanged += (_, _) => FollowSystemTheme();
        }
    }

    private void FollowSystemTheme()
    {
        if (themeChoice == SystemKey)
        {
            SetTheme(SystemKey);
        }
    }

    private void SetPlatform(string key)
    {
        bool android = key == AndroidKey;
        HomeLine.Text = android ? AndroidLine : WindowsLine;
        PlayRow.IsVisible = !android;
        ShowScreen(NavRail.HomeKey);
    }

    // Panel width min(1080, window - 2 * edge); title size clamp(2.5rem, 5.4vw, 4.6rem) with the top line at half size.
    private void FitToWindow()
    {
        double edge = this.FindResource("Edge") is double found ? found : 28;
        double widest = this.FindResource("PanelWidth") is double cap ? cap : 1080;
        double width = Stage.Bounds.Width;
        ScreenPanel.Width = Math.Max(0, Math.Min(widest, width - 2 * edge));
        double title = Math.Clamp(width * TitleViewportShare, TitleMinimum, TitleMaximum);
        TitleMain.FontSize = title;
        // The tight line heights (title .92, panel title 1.1) suit Lithos only; the system font's taller glyphs would be cut at the bottom.
        bool lithos = DataFolderFonts.IsInUse(TitleMain.FontFamily);
        TitleMain.LineHeight = lithos ? title * TitleLineHeight : double.NaN;
        PanelTitle.LineHeight = lithos ? PanelTitle.FontSize * PanelTitleLineHeight : double.NaN;
        TitleTop.FontSize = title / 2;
        TitleTop.Margin = new Thickness(0, 0, 0, title / 2 * 0.12);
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
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            return;
        }
        BeginMoveDrag(arguments);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // Escape closes the open panel (the concept's keydown); Ctrl+Shift+L flips Dark and Light (demo only, until Settings is built).
    protected override void OnKeyDown(KeyEventArgs arguments)
    {
        bool themeShortcut = arguments.Key == Key.L && arguments.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Shift);
        if (arguments.Key == Key.Escape && IsPanelOpen)
        {
            ShowScreen(NavRail.HomeKey);
            arguments.Handled = true;
        }
        else if (themeShortcut)
        {
            SetTheme(ActualThemeVariant == ThemeVariant.Light ? DarkKey : LightKey);
            arguments.Handled = true;
        }
        base.OnKeyDown(arguments);
    }
}
