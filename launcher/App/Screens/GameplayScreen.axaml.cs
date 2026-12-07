// FILE: launcher/App/Screens/GameplayScreen.axaml.cs
// WHAT: The Gameplay and graphics screen's behaviour (BUILD_PROMPT 5.5): reads launch-options for the install the stage found off the UI thread and shows the mode (Faithful unless the profile switched on an optional change, with the ISS-005 note while any change is locked on), the Gameplay changes and Comfort rows (locked ones with the "Locked on" badge and a switch that cannot move; the optional one shown but not switchable until runtime flags), the ReShade switch (off and disabled when ReShade is not installed or in conflict) and the Display selects with the exact launch arguments. A change runs graphics-set off the UI thread (the ReShade rename at once, the display in the active profile) and shows the result or the refusal; the stage hears the mode for Home's chip.
// ROLE: Screens
// TALKS TO: launcher/App/Screens/GameplayScreen.axaml, launcher/App/Screens/GameplayWording.cs, launcher/App/Design/PanelItem.cs, launcher/App/Design/SegmentedControl.cs, launcher/App/Design/SwitchControl.cs, launcher/Core/Actions/LaunchOptionsActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/DisplayResolution.cs, launcher/Core/Shapes/GameplayEntry.cs, launcher/Core/Shapes/GameplayMode.cs, launcher/Core/Shapes/GraphicsArguments.cs, launcher/Core/Shapes/LaunchOptions.cs, launcher/Core/Shapes/ReshadeState.cs
// EDIT HERE: every action is a settable Func so the headless tests never read a game folder; the sentences are in launcher/App/Screens/GameplayWording.cs.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using EEH.Core.Actions;
using EEH.Core.Shapes;
using EEH.Launcher.Design;

namespace EEH.Launcher.Screens;

public partial class GameplayScreen : UserControl
{
    private LaunchOptions? options;
    private string? installFolder;
    private bool showing;
    private bool running;
    private int loadGeneration;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public GameplayScreen()
    {
        InitializeComponent();
        ModeSwitch.AddSegment(GameplayWording.FaithfulKey, GameplayWording.FaithfulWords, null);
        ModeSwitch.AddSegment(GameplayWording.CustomKey, GameplayWording.CustomWords, null);
        WindowSelect.ItemsSource = new[] { GameplayWording.Windowed, GameplayWording.Fullscreen };
        LockedText.Inlines = new InlineCollection { new Run(GameplayWording.LockedLead) { FontWeight = FontWeight.SemiBold }, new Run(" " + GameplayWording.LockedText) };
        ReshadeSwitch.IsCheckedChanged += (_, _) => Changed(new GraphicsArguments(Reshade: ReshadeSwitch.IsChecked == true));
        ResolutionSelect.SelectionChanged += (_, _) => Changed(SizeArguments());
        WindowSelect.SelectionChanged += (_, _) => Changed(new GraphicsArguments(Windowed: WindowSelect.SelectedIndex == 0));
        Show(null, GameplayWording.NoInstallLine);
    }

    // Raised after every read and change with the options shown (null when they could not be read): the stage gives Home its mode chip.
    public event EventHandler<LaunchOptions?>? OptionsChanged;

    // The actions; the headless tests replace each one. They run on a worker thread.
    public Func<string?, ActionResult> ReadAction { get; set; } = LaunchOptionsActions.Read;

    public Func<GraphicsArguments, ActionResult> SetGraphicsAction { get; set; } = arguments => LaunchOptionsActions.SetGraphics(arguments);

    // The last read and the last change (the headless tests wait for them).
    public Task Loading { get; private set; } = Task.CompletedTask;

    public Task LastChange { get; private set; } = Task.CompletedTask;

    public LaunchOptions? Options => options;

    public string StatusLine => GraphicsStatus.Text ?? string.Empty;

    public SegmentedControl Mode => ModeSwitch;

    public SwitchControl Reshade => ReshadeSwitch;

    public ComboBox Resolution => ResolutionSelect;

    public ComboBox WindowMode => WindowSelect;

    public StackPanel GameplayRows => GameplayList;

    public StackPanel ComfortRows => ComfortList;

    // The install the stage found; a new folder reads the options again (null: the screen says to choose one).
    public string? InstallFolder
    {
        get => installFolder;
        set
        {
            if (value != installFolder)
            {
                installFolder = value;
                Loading = LoadAsync();
            }
        }
    }

    // The stage calls it when the screen opens.
    public Task RefreshAsync() => Loading = LoadAsync();

    private async Task LoadAsync()
    {
        int mine = ++loadGeneration;
        string? folder = installFolder;
        var read = ReadAction;
        ActionResult? result = folder is null ? null : await Task.Run(() => ActionResult.Guarded(() => read(folder), GameplayWording.StoppedSentence));
        if (mine != loadGeneration)
        {
            return;
        }
        LaunchOptions? found = result?.Ok == true ? result.Data?.GetValueOrDefault(LaunchOptionsActions.OptionsKey) as LaunchOptions : null;
        Show(found, result is null ? GameplayWording.NoInstallLine : found is null ? result.Error?.Message ?? GameplayWording.NoResult : null);
    }

    // Fills every part from one LaunchOptions; the change handlers are quiet meanwhile.
    private void Show(LaunchOptions? shown, string? problem)
    {
        showing = true;
        options = shown;
        ShowMode(shown);
        ShowRows(GameplayList, shown?.Gameplay ?? []);
        ShowRows(ComfortList, shown?.Comfort ?? []);
        ShowGraphics(shown);
        Announce(problem ?? string.Empty);
        showing = false;
        SetEnabled();
        OptionsChanged?.Invoke(this, shown);
    }

    private void ShowMode(LaunchOptions? shown)
    {
        GameplayMode mode = shown?.Mode ?? GameplayMode.Faithful;
        ModeSwitch.Choose(mode == GameplayMode.Faithful ? GameplayWording.FaithfulKey : GameplayWording.CustomKey);
        // No core action stores a mode yet (Phase 5): only the mode the profile has is offered, so the switch never shows a choice that was not kept.
        ModeSwitch.SetSegmentEnabled(GameplayWording.FaithfulKey, shown?.Mode == GameplayMode.Faithful, GameplayWording.OptionalHelp);
        ModeSwitch.SetSegmentEnabled(GameplayWording.CustomKey, shown?.Mode == GameplayMode.Custom, GameplayWording.OptionalHelp);
        ModeLine.Text = GameplayWording.ModeLine(mode);
        LockedNote.IsVisible = shown?.FaithfulAvailable != true;
    }

    // One row per entry: the title, "<patch>, built in" or "optional", and on the right the lock badge (locked) and a switch nobody can move in Phase 4.
    private void ShowRows(StackPanel list, IReadOnlyList<GameplayEntry> entries)
    {
        list.Children.Clear();
        foreach (GameplayEntry entry in entries)
        {
            var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
            if (entry.Locked)
            {
                right.Children.Add(PanelItem.IconBadge(this, "IconLock", GameplayWording.LockedBadge));
            }
            var lever = new SwitchControl { IsChecked = entry.On, IsEnabled = false };
            AutomationProperties.SetName(lever, entry.Locked ? $"{entry.Title} (locked)" : entry.Title);
            AutomationProperties.SetHelpText(lever, entry.Locked ? GameplayWording.LockedBadge : GameplayWording.OptionalHelp);
            right.Children.Add(lever);
            list.Children.Add(PanelItem.Build(null, entry.Title, GameplayWording.EntryLine(entry), right));
        }
        if (entries.Count == 0)
        {
            list.Children.Add(PanelItem.Build(null, GameplayWording.NothingTitle, GameplayWording.NothingLine, null));
        }
    }

    // The ReShade switch shows the game folder's state (not the profile's wish); the selects show the profile's display.
    private void ShowGraphics(LaunchOptions? shown)
    {
        ReshadeState state = shown?.Reshade ?? ReshadeState.NotInstalled;
        ReshadeSwitch.IsChecked = state == ReshadeState.On;
        ReshadeLine.Text = GameplayWording.ReshadeLine(state);
        AutomationProperties.SetHelpText(ReshadeSwitch, ReshadeLine.Text);
        IReadOnlyList<DisplayResolution> sizes = shown?.Resolutions ?? [];
        ResolutionSelect.ItemsSource = sizes.Select(GameplayWording.SizeText).ToList();
        ResolutionSelect.SelectedIndex = shown is null ? -1 : IndexOf(sizes, shown.Display.Width, shown.Display.Height);
        WindowSelect.SelectedIndex = shown is null ? -1 : shown.Display.Windowed ? 0 : 1;
        ArgumentsLine.Text = shown is null ? string.Empty : GameplayWording.ArgumentsLine(shown.Arguments);
    }

    private static int IndexOf(IReadOnlyList<DisplayResolution> sizes, int width, int height)
    {
        for (int index = 0; index < sizes.Count; index++)
        {
            if (sizes[index].Width == width && sizes[index].Height == height)
            {
                return index;
            }
        }
        return -1;
    }

    private GraphicsArguments SizeArguments()
    {
        IReadOnlyList<DisplayResolution> sizes = options?.Resolutions ?? [];
        int index = ResolutionSelect.SelectedIndex;
        return index < 0 || index >= sizes.Count ? new GraphicsArguments() : new GraphicsArguments(Width: sizes[index].Width, Height: sizes[index].Height);
    }

    // A user change (not one Show made) runs graphics-set on the install; nothing runs while another change runs or without options.
    private void Changed(GraphicsArguments wanted)
    {
        if (showing || running || options is null || installFolder is null || wanted == new GraphicsArguments())
        {
            return;
        }
        LastChange = ChangeAsync(wanted with { Path = installFolder });
    }

    private async Task ChangeAsync(GraphicsArguments wanted)
    {
        running = true;
        SetEnabled();
        Announce(wanted.Reshade is null ? GameplayWording.SavingLine : GameplayWording.SwitchingLine);
        var set = SetGraphicsAction;
        ActionResult result = await Task.Run(() => ActionResult.Guarded(() => set(wanted), GameplayWording.StoppedSentence));
        running = false;
        LaunchOptions? after = result.Ok ? result.Data?.GetValueOrDefault(LaunchOptionsActions.OptionsKey) as LaunchOptions : null;
        if (after is not null)
        {
            Show(after, null);
        }
        else
        {
            Show(options, null);
        }
        Announce(GameplayWording.Outcome(result, wanted.Reshade));
    }

    private void SetEnabled()
    {
        bool ready = options is not null && !running;
        ReshadeSwitch.IsEnabled = ready && options!.Reshade is ReshadeState.On or ReshadeState.Off;
        ResolutionSelect.IsEnabled = ready && options!.Resolutions.Count > 0;
        WindowSelect.IsEnabled = ready;
    }

    // A polite live region, hidden while empty.
    private void Announce(string sentence)
    {
        GraphicsStatus.IsVisible = sentence.Length > 0;
        GraphicsStatus.Text = sentence;
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: the stage, launcher/App/MainWindow.axaml.cs, hosts this screen, sets the install folder and calls RefreshAsync when it opens)
}
