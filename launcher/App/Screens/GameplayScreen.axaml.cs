// FILE: launcher/App/Screens/GameplayScreen.axaml.cs
// WHAT: The Gameplay and graphics screen's behaviour (BUILD_PROMPT 5.5, Phase 5): reads launch-options for the install the stage found off the UI thread and shows the mode (Faithful when every gameplay change is off, with the line of what still differs from the original; both segments work while the patch can switch, and choosing one runs gameplay-set with that mode), the note with the reason while the patch cannot switch, the Gameplay changes and Comfort rows (real switches that run gameplay-set for one key; locked-on rows with the "Locked on" badge while the patch cannot switch; the unlock-all row says how the unreleased heroes are earned when it is off), the ReShade row (2026-12-13: the optional add-on, launcher/App/Screens/GameplayReshadeSection.axaml.cs; after an install or a take-over the active profile's wish is set on, so Play keeps it), the ReShade switch (hidden when no ReShade is installed, disabled in conflict) and the Display selects with the exact launch arguments. A change runs graphics-set or gameplay-set off the UI thread (the ReShade rename at once; the display and the switches in the active profile) and shows the result or the refusal; the stage hears the mode for Home's chip.
// ROLE: Screens
// TALKS TO: launcher/App/Screens/GameplayScreen.axaml, launcher/App/Screens/GameplayWording.cs, launcher/App/Screens/GameplayReshadeSection.axaml.cs, launcher/App/Design/PanelItem.cs, launcher/App/Design/SegmentedControl.cs, launcher/App/Design/SwitchControl.cs, launcher/Core/Actions/LaunchOptionsActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/DisplayResolution.cs, launcher/Core/Actions/FlagsActions.cs, launcher/Core/Shapes/GameplayArguments.cs, launcher/Core/Shapes/GameplayEntry.cs, launcher/Core/Shapes/GameplayMode.cs, launcher/Core/Shapes/GraphicsArguments.cs, launcher/Core/Shapes/LaunchOptions.cs, launcher/Core/Shapes/ReshadeState.cs, launcher/App/Screens/GameplayReshadeSection.axaml, launcher/Core/Actions/ReshadeInstallActions.cs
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
    private readonly List<(SwitchControl Lever, GameplayEntry Entry)> levers = [];

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public GameplayScreen()
    {
        InitializeComponent();
        ModeSwitch.AddSegment(GameplayWording.FaithfulKey, GameplayWording.FaithfulWords, null);
        ModeSwitch.AddSegment(GameplayWording.CustomKey, GameplayWording.CustomWords, null);
        WindowSelect.ItemsSource = new[] { GameplayWording.Windowed, GameplayWording.Fullscreen };
        ModeSwitch.SelectionChanged += (_, key) => ModeChosen(key);
        ReshadeSwitch.IsCheckedChanged += (_, _) => Changed(new GraphicsArguments(Reshade: ReshadeSwitch.IsChecked == true));
        ResolutionSelect.SelectionChanged += (_, _) => Changed(SizeArguments());
        WindowSelect.SelectionChanged += (_, _) => Changed(new GraphicsArguments(Windowed: WindowSelect.SelectedIndex == 0));
        ModsButton.Click += (_, _) => ModsChosen?.Invoke(this, EventArgs.Empty);
        ReshadeAddOn.AnnounceAction = Announce;
        ReshadeAddOn.Changed += (_, operation) => ReshadeChanged(operation);
        Show(null, GameplayWording.NoInstallLine);
    }

    // Phase 6: Open Mods on the texture pack row (the stage opens the Mods panel), and a mode change that was saved (the stage reads Mods again: Faithful
    // switches gameplay mods off).
    public event EventHandler? ModsChosen;

    public event EventHandler? ModeSaved;

    // The stage's sheet (title, body, confirm word, destructive); until the stage sets it nothing is ever confirmed.
    public Func<string, string, string, bool, Task<bool>> ConfirmAction { get; set; } = (_, _, _, _) => Task.FromResult(false);

    // Raised after every read and change with the options shown (null when they could not be read): the stage gives Home its mode chip.
    public event EventHandler<LaunchOptions?>? OptionsChanged;

    // The actions; the headless tests replace each one. They run on a worker thread.
    public Func<string?, ActionResult> ReadAction { get; set; } = LaunchOptionsActions.Read;

    public Func<GraphicsArguments, ActionResult> SetGraphicsAction { get; set; } = arguments => LaunchOptionsActions.SetGraphics(arguments);

    public Func<GameplayArguments, ActionResult> SetGameplayAction { get; set; } = arguments => LaunchOptionsActions.SetGameplay(arguments);

    // The last read and the last change (the headless tests wait for them).
    public Task Loading { get; private set; } = Task.CompletedTask;

    public Task LastChange { get; private set; } = Task.CompletedTask;

    public LaunchOptions? Options => options;

    public string StatusLine => GraphicsStatus.Text ?? string.Empty;

    public SegmentedControl Mode => ModeSwitch;

    public SwitchControl Reshade => ReshadeSwitch;

    // The optional ReShade add-on's row (the stage hands it the sheet and the toast; the app's desktop start allows its daily check).
    public GameplayReshadeSection ReshadeSection => ReshadeAddOn;

    public bool ReshadeSwitchShown => ReshadeSwitchRow.IsVisible;

    public ComboBox Resolution => ResolutionSelect;

    public ComboBox WindowMode => WindowSelect;

    public StackPanel GameplayRows => GameplayList;

    public StackPanel ComfortRows => ComfortList;

    public bool LockedNoteShown => LockedNote.IsVisible;

    // The switch of one row by its key (null when that row is not shown), for the headless tests.
    public SwitchControl? LeverOf(string key) => levers.Find(pair => pair.Entry.Patch == key).Lever;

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
                ReshadeAddOn.InstallFolder = value;
            }
        }
    }

    // The stage calls it when the screen opens.
    public Task RefreshAsync()
    {
        ReshadeAddOn.RefreshAsync();
        return Loading = LoadAsync();
    }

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
        levers.Clear();
        ShowRows(GameplayList, shown?.Gameplay ?? []);
        ShowRows(ComfortList, shown?.Comfort ?? []);
        ShowGraphics(shown);
        Announce(problem ?? string.Empty);
        showing = false;
        SetEnabled();
        OptionsChanged?.Invoke(this, shown);
    }

    // The mode the profile has is chosen; the other segment works only while the patch can switch (ModeChoosable). The note says why not.
    private void ShowMode(LaunchOptions? shown)
    {
        GameplayMode mode = shown?.Mode ?? GameplayMode.Faithful;
        ModeSwitch.Choose(mode == GameplayMode.Faithful ? GameplayWording.FaithfulKey : GameplayWording.CustomKey);
        ModeLine.Text = GameplayWording.ModeLine(mode);
        FaithfulNote.Text = GameplayWording.FaithfulNote;
        FaithfulNote.IsVisible = shown is not null && mode == GameplayMode.Faithful;
        string? reason = shown is null || shown.FlagsSupported ? null : shown.FlagsReason;
        LockedNote.IsVisible = reason is not null;
        LockedText.Inlines = new InlineCollection { new Run(GameplayWording.LockedLead) { FontWeight = FontWeight.SemiBold }, new Run(" " + (reason ?? string.Empty)) };
    }

    // One row per entry: the title, its line, and on the right the lock badge (locked) and the switch (it moves only when not locked).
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
            AutomationProperties.SetHelpText(lever, GameplayWording.SwitchHelpOf(entry, FlagsActions.UnlockAllKey, FlagsActions.SkipTutorialKey));
            lever.IsCheckedChanged += (_, _) => Switched(entry, lever.IsChecked == true);
            levers.Add((lever, entry));
            right.Children.Add(lever);
            list.Children.Add(PanelItem.Build(null, entry.Title, GameplayWording.EntryLine(entry, FlagsActions.UnlockAllKey, FlagsActions.SkipTutorialKey), right));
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
        ReshadeSwitchRow.IsVisible = state != ReshadeState.NotInstalled;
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
        if (CanChange() && wanted != new GraphicsArguments())
        {
            var set = SetGraphicsAction;
            GraphicsArguments asked = wanted with { Path = installFolder };
            string busy = wanted.Reshade is null ? GameplayWording.SavingLine : GameplayWording.SwitchingLine;
            LastChange = ChangeAsync(() => set(asked), busy, result => GameplayWording.Outcome(result, wanted.Reshade));
        }
    }

    // A user's switch (not one Show made) runs gameplay-set for that key on the active profile.
    private void Switched(GameplayEntry entry, bool on)
    {
        if (CanChange() && !entry.Locked && on != entry.On)
        {
            var set = SetGameplayAction;
            var asked = new GameplayArguments(Path: installFolder, Key: entry.Patch, On: on);
            LastChange = ChangeAsync(() => set(asked), GameplayWording.GameplaySavingLine, GameplayWording.GameplayOutcome);
        }
    }

    // A user's mode choice (not one Show made) runs gameplay-set with that mode: faithful turns every gameplay change off, custom every one on.
    private void ModeChosen(string key)
    {
        string shownKey = options?.Mode == GameplayMode.Custom ? GameplayWording.CustomKey : GameplayWording.FaithfulKey;
        if (CanChange() && options!.ModeChoosable && key != shownKey)
        {
            LastChange = ChooseModeAsync(key, shownKey);
        }
    }

    // Faithful means none (H1): with gameplay mods on, Faithful asks first (they are switched off); a No puts the segment back.
    private async Task ChooseModeAsync(string key, string shownKey)
    {
        IReadOnlyList<string> mods = options!.GameplayMods ?? [];
        running = true;
        bool asked = key == GameplayWording.FaithfulKey && mods.Count > 0;
        bool yes = !asked || await ConfirmAction(GameplayWording.FaithfulModsTitle, GameplayWording.FaithfulModsBody(mods), GameplayWording.FaithfulModsConfirm, false);
        running = false;
        if (!yes)
        {
            showing = true;
            ModeSwitch.Choose(shownKey);
            showing = false;
            return;
        }
        var set = SetGameplayAction;
        var arguments = new GameplayArguments(Path: installFolder, Mode: key);
        await ChangeAsync(() => set(arguments), GameplayWording.GameplaySavingLine, GameplayWording.GameplayOutcome);
        ModeSaved?.Invoke(this, EventArgs.Empty);
    }

    // After the add-on row wrote the game folder: an install or a take-over sets the active profile's wish on (a new profile has it off, and Play
    // would rename the new d3d9.dll away); an update or a remove reads the options again.
    private void ReshadeChanged(string operation)
    {
        if (installFolder is not null && operation is ReshadeInstallActions.InstallOperation or ReshadeInstallActions.AdoptOperation)
        {
            var set = SetGraphicsAction;
            GraphicsArguments asked = new(Path: installFolder, Reshade: true);
            LastChange = ChangeAsync(() => set(asked), GameplayWording.SwitchingLine, result => result.Ok ? string.Empty : GameplayWording.Outcome(result, true));
            return;
        }
        Loading = LoadAsync();
    }

    private bool CanChange() => !showing && !running && options is not null && installFolder is not null;

    // Runs one change off the UI thread; shows the options it returns (or the ones before, which puts a refused switch back) and the outcome sentence.
    private async Task ChangeAsync(Func<ActionResult> change, string busyLine, Func<ActionResult, string> outcome)
    {
        running = true;
        SetEnabled();
        Announce(busyLine);
        ActionResult result = await Task.Run(() => ActionResult.Guarded(change, GameplayWording.StoppedSentence));
        running = false;
        LaunchOptions? after = result.Ok ? result.Data?.GetValueOrDefault(LaunchOptionsActions.OptionsKey) as LaunchOptions : null;
        Show(after ?? options, null);
        Announce(outcome(result));
    }

    private void SetEnabled()
    {
        bool ready = options is not null && !running;
        ReshadeSwitch.IsEnabled = ready && options!.Reshade is ReshadeState.On or ReshadeState.Off;
        ResolutionSelect.IsEnabled = ready && options!.Resolutions.Count > 0;
        WindowSelect.IsEnabled = ready;
        foreach ((SwitchControl lever, GameplayEntry entry) in levers)
        {
            lever.IsEnabled = ready && !entry.Locked;
        }
        string currentKey = options?.Mode == GameplayMode.Custom ? GameplayWording.CustomKey : GameplayWording.FaithfulKey;
        bool choosable = ready && options!.ModeChoosable;
        string help = options?.FlagsReason ?? GameplayWording.LockedHelp;
        bool shown = options is not null;
        ModeSwitch.SetSegmentEnabled(GameplayWording.FaithfulKey, choosable || (shown && currentKey == GameplayWording.FaithfulKey), help);
        ModeSwitch.SetSegmentEnabled(GameplayWording.CustomKey, choosable || (shown && currentKey == GameplayWording.CustomKey), help);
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
