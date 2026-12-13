// FILE: launcher/Tests/Screens/GameplayScreenTests.cs
// WHAT: Headless tests of the Gameplay and graphics screen with stubbed launch-options, graphics-set and gameplay-set actions (no install, profile or d3d9.dll is ever touched): no install says to choose one with every control off, the Locked-on rows with their badge, built-in line and switches nobody can move, Custom shown with the one-paragraph note and the core's reason while the patch cannot switch, the empty-list row, Phase 5 switches (a flip calls gameplay-set with that key, a refused flip goes back, the unlock-all row says how the premium heroes are earned, an ordinary row reads "<patch>, optional" with its help text) and the Mode segment (both choosable, a choice calls gameplay-set with the mode), the ReShade switch showing the folder's state and off for not installed and conflict, a ReShade, resolution or window change calling graphics-set on the install with only what changed, a refused change putting the shown state back with the core's sentence, the mode handed to Home, and (Phase 6, decision H1) Faithful asking before it switches gameplay mods off, with Open Mods enabled.
// ROLE: Tests
// TALKS TO: launcher/App/Screens/GameplayScreen.axaml, launcher/App/Screens/GameplayScreen.axaml.cs, launcher/App/Screens/GameplayWording.cs, launcher/App/Design/SwitchControl.cs, launcher/App/Design/Spring.cs, launcher/Tests/Screens/GameFilesScreenTests.cs, launcher/Core/Actions/LaunchOptionsActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/LaunchOptions.cs, launcher/Core/Shapes/GameplayEntry.cs, launcher/Core/Shapes/ReshadeState.cs, launcher/Core/Shapes/ProfileDisplay.cs, launcher/Core/Shapes/DisplayResolution.cs, launcher/Core/Shapes/GraphicsArguments.cs, launcher/Core/Shapes/GameplayArguments.cs, launcher/Core/Rules/GameplayRules.cs, launcher/Core/Actions/FlagsActions.cs
// EDIT HERE: Options builds the launch options a test needs (two locked Gameplay rows, one Comfort row, the patch unable to switch, ReShade off, 1920 x 1080 fullscreen).

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using EEH.Core.Actions;
using EEH.Core.Rules;
using EEH.Core.Shapes;
using EEH.Launcher.Design;
using EEH.Launcher.Screens;
using Xunit;

namespace EEH.Tests;

public sealed class GameplayScreenTests
{
    private const string Folder = "C:\\eeh-no-such-install";

    private static readonly GameplayEntry Companions = new("companions_xp", "gameplay_modification", "Companions get 60% experience", true, true, "built in (ISS-005)");
    private static readonly GameplayEntry Heroes = new("all_heroes", "gameplay_modification", "All heroes available", true, true, "built in (ISS-005)");
    private static readonly GameplayEntry Tutorial = new("skip_tutorial", "qol", "Skip the home tutorial", true, true, "built in (ISS-005)");
    private static readonly DisplayResolution Full = new(1920, 1080);
    private static readonly DisplayResolution Small = new(1280, 720);
    private const string Reason = "Repair to use the gameplay switches.";
    private static readonly GameplayEntry UnlockAll = new(FlagsActions.UnlockAllKey, "gameplay_modification", "All heroes available", false, false, null);
    private static readonly GameplayEntry Rate = new("Patch_FinishLevelHelper_GetPartyExp_Rate", "gameplay_modification", "Companions get 60% experience", true, false, null);
    private static readonly GameplayEntry Roll = new("Patch_HeroControl_NoLeftRoll", "qol", "No roll on left double-click", true, false, null);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // Reading answers "no options" and graphics-set fails the test, unless a test opts in.
    public static void StubActions(GameplayScreen screen)
    {
        screen.ReadAction = _ => ActionResult.Failure(ErrorCode.InstallNotFound, "No install was found.");
        screen.SetGraphicsAction = _ => throw new Xunit.Sdk.XunitException("graphics-set was not stubbed");
        screen.SetGameplayAction = _ => throw new Xunit.Sdk.XunitException("gameplay-set was not stubbed");
    }

    public static LaunchOptions Options(ReshadeState reshade = ReshadeState.Off, bool windowed = false, int width = 1920, int height = 1080,
        IReadOnlyList<GameplayEntry>? gameplay = null, IReadOnlyList<GameplayEntry>? comfort = null, bool flagsSupported = false)
    {
        IReadOnlyList<GameplayEntry> rows = gameplay ?? [Companions, Heroes];
        IReadOnlyList<GameplayEntry> quality = comfort ?? [Tutorial];
        return new LaunchOptions("main", GameplayRules.ModeOf(rows), GameplayRules.ModeChoosable(rows), rows, quality, reshade, reshade == ReshadeState.On,
            new ProfileDisplay(width, height, windowed), [Full, Small], ["-screen-fullscreen", windowed ? "0" : "1", "-screen-width", $"{width}", "-screen-height", $"{height}"],
            flagsSupported, flagsSupported ? null : Reason);
    }

    private static ActionResult Found(LaunchOptions options) => ActionResult.Success(new Dictionary<string, object?> { [LaunchOptionsActions.OptionsKey] = options });

    private static GameplayScreen Open(LaunchOptions? options)
    {
        var screen = new GameplayScreen();
        StubActions(screen);
        if (options is not null)
        {
            screen.ReadAction = _ => Found(options);
        }
        var window = new Window { Width = 1080, Height = 900, Content = new ScrollViewer { Content = screen } };
        Spring.SetReducedMotion(window, true);
        window.Show();
        screen.InstallFolder = Folder;
        GameFilesScreenTests.Wait(screen.Loading);
        return screen;
    }

    private static List<string> Texts(Control root) => root.GetLogicalDescendants().OfType<TextBlock>().Select(text => text.Text ?? string.Empty).ToList();

    private static List<SwitchControl> Levers(Control root) => root.GetLogicalDescendants().OfType<SwitchControl>().ToList();

    // ===== 3. RUN: what executes when this file is used =====
    [AvaloniaFact]
    public void WithoutAnInstallItSaysToChooseOneAndNothingCanChange()
    {
        var screen = new GameplayScreen();
        StubActions(screen);
        new Window { Content = screen }.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(GameplayWording.NoInstallLine, screen.StatusLine);
        Assert.False(screen.Reshade.IsEnabled);
        Assert.False(screen.Resolution.IsEnabled);
        Assert.False(screen.WindowMode.IsEnabled);
        Assert.False(screen.Mode.IsSegmentEnabled(GameplayWording.CustomKey));
        Assert.False(screen.Mode.IsSegmentEnabled(GameplayWording.FaithfulKey));
    }

    // A patch that cannot switch: each row has its title, "<patch>, built in", the Locked on badge and a switch shown on that nobody can move; the mode
    // is Custom (every change runs) with only Custom offered, and the one-paragraph note (bold lead-in, then the core's reason), as in the concept.
    [AvaloniaFact]
    public void LockedRowsShowTheirBadgeAndTheReasonWhileThePatchCannotSwitch()
    {
        var screen = Open(Options());
        Assert.Equal(GameplayWording.CustomKey, screen.Mode.SelectedKey);
        Assert.True(screen.Mode.IsSegmentEnabled(GameplayWording.CustomKey));
        Assert.False(screen.Mode.IsSegmentEnabled(GameplayWording.FaithfulKey));
        Assert.Equal(GameplayWording.CustomLine, screen.FindControl<TextBlock>("ModeLine")!.Text);
        Assert.False(screen.FindControl<TextBlock>("FaithfulNote")!.IsVisible);
        Assert.True(screen.LockedNoteShown);
        var runs = screen.FindControl<TextBlock>("LockedText")!.Inlines!.OfType<Run>().ToList();
        Assert.Equal([GameplayWording.LockedLead, " " + Reason], runs.Select(run => run.Text));
        Assert.Equal(FontWeight.SemiBold, runs[0].FontWeight);
        List<string> texts = Texts(screen.GameplayRows);
        Assert.Contains(Companions.Title, texts);
        Assert.Contains("companions_xp, built in", texts);
        Assert.Contains(Heroes.Title, texts);
        Assert.Equal(2, texts.Count(text => text == GameplayWording.LockedBadge));
        Assert.All(Levers(screen.GameplayRows), lever => Assert.True(lever.IsChecked == true && !lever.IsEnabled));
        Assert.Equal($"{Companions.Title} (locked)", AutomationProperties.GetName(Levers(screen.GameplayRows)[0]));
        Assert.Contains(Tutorial.Title, Texts(screen.ComfortRows));
    }

    // No rows (a catalogue-less plain install): the empty-state row, Faithful chosen, the locked note hidden.
    [AvaloniaFact]
    public void EmptyListsShowTheNothingListedRow()
    {
        var screen = Open(Options(gameplay: [], comfort: [], flagsSupported: true));
        Assert.Contains(GameplayWording.NothingTitle, Texts(screen.GameplayRows));
        Assert.Contains(GameplayWording.NothingTitle, Texts(screen.ComfortRows));
        Assert.Empty(Levers(screen.GameplayRows));
        Assert.Equal(GameplayWording.FaithfulKey, screen.Mode.SelectedKey);
        Assert.False(screen.LockedNoteShown);
    }

    // Phase 5 switches: rows can move, the unlock-all row says the unreleased heroes' earn route, and a flip calls gameplay-set with only that key; the
    // options it returns are shown with the saved sentence.
    [AvaloniaFact]
    public void ASwitchFlipCallsGameplaySetWithThatKey()
    {
        var screen = Open(Options(gameplay: [Rate, UnlockAll], comfort: [Roll], flagsSupported: true));
        Assert.False(screen.LockedNoteShown);
        Assert.All(Levers(screen), lever => Assert.True(lever.IsEnabled));
        Assert.Contains(GameplayWording.UnlockAllLine, Texts(screen.GameplayRows));
        Assert.Contains("Desert level 14", GameplayWording.UnlockAllLine);
        Assert.Equal(GameplayWording.SkipTutorialLine, GameplayWording.EntryLine(Roll with { Patch = FlagsActions.SkipTutorialKey }, FlagsActions.UnlockAllKey, FlagsActions.SkipTutorialKey));
        // An ordinary switch reads "<patch>, optional" as in the concept, and every switch tells a screen reader its line and what it does.
        Assert.Contains($"{Roll.Patch}, optional", Texts(screen.ComfortRows));
        Assert.Equal($"{Roll.Patch}, optional {GameplayWording.SwitchHelp}", AutomationProperties.GetHelpText(screen.LeverOf(Roll.Patch)!));
        Assert.Equal($"{GameplayWording.UnlockAllLine} {GameplayWording.SwitchHelp}", AutomationProperties.GetHelpText(screen.LeverOf(FlagsActions.UnlockAllKey)!));
        Assert.Equal(GameplayWording.LockedHelp, GameplayWording.SwitchHelpOf(Roll with { Locked = true }, FlagsActions.UnlockAllKey, FlagsActions.SkipTutorialKey));
        Assert.Equal(GameplayWording.CustomKey, screen.Mode.SelectedKey);
        var calls = new List<GameplayArguments>();
        screen.SetGameplayAction = wanted =>
        {
            calls.Add(wanted);
            return Found(Options(gameplay: [Rate, UnlockAll with { On = true }], comfort: [Roll], flagsSupported: true));
        };
        screen.LeverOf(FlagsActions.UnlockAllKey)!.IsChecked = true;
        GameFilesScreenTests.Wait(screen.LastChange);
        Assert.Equal([new GameplayArguments(Path: Folder, Key: FlagsActions.UnlockAllKey, On: true)], calls);
        Assert.True(screen.LeverOf(FlagsActions.UnlockAllKey)!.IsChecked);
        Assert.Equal(GameplayWording.GameplaySavedLine, screen.StatusLine);
        screen.LeverOf(Roll.Patch)!.IsChecked = false;
        GameFilesScreenTests.Wait(screen.LastChange);
        Assert.Equal(new GameplayArguments(Path: Folder, Key: Roll.Patch, On: false), calls[^1]);
    }

    // A refused flip (the core's FLAGS_UNSUPPORTED, say) puts the switch back and shows the core's sentence.
    [AvaloniaFact]
    public void ARefusedSwitchGoesBack()
    {
        var screen = Open(Options(gameplay: [Rate], comfort: [], flagsSupported: true));
        const string Refusal = "This patch cannot switch gameplay changes. Nothing was changed.";
        screen.SetGameplayAction = _ => ActionResult.Failure(ErrorCode.FlagsUnsupported, Refusal);
        screen.LeverOf(Rate.Patch)!.IsChecked = false;
        GameFilesScreenTests.Wait(screen.LastChange);
        Assert.True(screen.LeverOf(Rate.Patch)!.IsChecked);
        Assert.Equal(Refusal, screen.StatusLine);
    }

    // The Mode segment: both choosable while the patch can switch; Faithful calls gameplay-set with the mode and shows Faithful after it.
    [AvaloniaFact]
    public void ChoosingFaithfulCallsGameplaySetWithTheMode()
    {
        var screen = Open(Options(gameplay: [Rate, UnlockAll], comfort: [Roll], flagsSupported: true));
        Assert.True(screen.Mode.IsSegmentEnabled(GameplayWording.FaithfulKey));
        Assert.True(screen.Mode.IsSegmentEnabled(GameplayWording.CustomKey));
        var calls = new List<GameplayArguments>();
        screen.SetGameplayAction = wanted =>
        {
            calls.Add(wanted);
            return Found(Options(gameplay: [Rate with { On = false }, UnlockAll], comfort: [Roll], flagsSupported: true));
        };
        screen.Mode.Choose(GameplayWording.FaithfulKey);
        GameFilesScreenTests.Wait(screen.LastChange);
        Assert.Equal([new GameplayArguments(Path: Folder, Mode: GameplayWording.FaithfulKey)], calls);
        Assert.Equal(GameplayWording.FaithfulKey, screen.Mode.SelectedKey);
        Assert.Equal(GameplayWording.FaithfulLine, screen.FindControl<TextBlock>("ModeLine")!.Text);
        TextBlock note = screen.FindControl<TextBlock>("FaithfulNote")!;
        Assert.True(note.IsVisible);
        Assert.Equal(GameplayWording.FaithfulNote, note.Text);
        Assert.Contains("Wizard", note.Text);
        Assert.Contains("resource shop buys nothing", note.Text);
        Assert.Equal(Avalonia.Layout.HorizontalAlignment.Stretch, note.HorizontalAlignment);
        // The Mode control is a group that screen readers announce (a control element with its name), not a bare container.
        var peer = Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(screen.Mode);
        Assert.Equal(Avalonia.Automation.Peers.AutomationControlType.Group, peer.GetAutomationControlType());
        Assert.True(peer.IsControlElement());
        Assert.True(screen.LeverOf(Roll.Patch)!.IsChecked);
    }

    // Phase 6, Faithful means none (H1): with gameplay mods on, Faithful asks first naming them; No puts Custom back and changes nothing, yes calls gameplay-set.
    [AvaloniaFact]
    public void FaithfulAsksBeforeSwitchingGameplayModsOff()
    {
        var screen = Open(Options(gameplay: [Rate], comfort: [], flagsSupported: true) with { GameplayMods = ["Bravo"] });
        var asked = new List<(string Title, string Body)>();
        bool answer = false;
        screen.ConfirmAction = (title, body, _, _) =>
        {
            asked.Add((title, body));
            return Task.FromResult(answer);
        };
        var calls = new List<GameplayArguments>();
        screen.SetGameplayAction = wanted =>
        {
            calls.Add(wanted);
            return Found(Options(gameplay: [Rate with { On = false }], comfort: [], flagsSupported: true));
        };
        bool saved = false;
        screen.ModeSaved += (_, _) => saved = true;
        screen.Mode.Choose(GameplayWording.FaithfulKey);
        GameFilesScreenTests.Wait(screen.LastChange);
        Assert.Equal([(GameplayWording.FaithfulModsTitle, GameplayWording.FaithfulModsBody(["Bravo"]))], asked);
        Assert.Contains("Bravo is switched off", asked[0].Body);
        Assert.Empty(calls);
        Assert.Equal(GameplayWording.CustomKey, screen.Mode.SelectedKey);
        answer = true;
        screen.Mode.Choose(GameplayWording.FaithfulKey);
        GameFilesScreenTests.Wait(screen.LastChange);
        Assert.Equal([new GameplayArguments(Path: Folder, Mode: GameplayWording.FaithfulKey)], calls);
        Assert.True(saved);
        Assert.True(screen.FindControl<Button>("ModsButton")!.IsEnabled);
    }

    // The ReShade switch shows the folder's state: off and disabled with the reason when d3d9.dll is missing or both names exist.
    [AvaloniaFact]
    public void TheReshadeSwitchShowsTheFolderState()
    {
        var off = Open(Options(ReshadeState.Off));
        Assert.True(off.Reshade.IsEnabled);
        Assert.False(off.Reshade.IsChecked);
        var on = Open(Options(ReshadeState.On));
        Assert.True(on.Reshade.IsChecked);
        Assert.Equal(GameplayWording.ReshadeLine(ReshadeState.On), on.FindControl<TextBlock>("ReshadeLine")!.Text);
        foreach (var (state, line) in new[] { (ReshadeState.NotInstalled, GameplayWording.NotInstalledLine), (ReshadeState.Conflict, GameplayWording.ConflictLine) })
        {
            var screen = Open(Options(state));
            Assert.False(screen.Reshade.IsEnabled);
            Assert.False(screen.Reshade.IsChecked);
            Assert.Equal(line, screen.FindControl<TextBlock>("ReshadeLine")!.Text);
            Assert.Equal(line, AutomationProperties.GetHelpText(screen.Reshade));
        }
    }

    // A ReShade flip calls graphics-set on the install with only reshade; the new state and the result line follow; Home's mode is handed out after each change.
    [AvaloniaFact]
    public void FlippingReshadeCallsGraphicsSetOnTheInstall()
    {
        var screen = Open(Options(ReshadeState.Off));
        var calls = new List<GraphicsArguments>();
        var handed = new List<LaunchOptions?>();
        screen.OptionsChanged += (_, options) => handed.Add(options);
        screen.SetGraphicsAction = wanted =>
        {
            calls.Add(wanted);
            return Found(Options(ReshadeState.On));
        };
        screen.Reshade.IsChecked = true;
        GameFilesScreenTests.Wait(screen.LastChange);
        Assert.Equal([new GraphicsArguments(Path: Folder, Reshade: true)], calls);
        Assert.True(screen.Reshade.IsChecked);
        Assert.Equal(GameplayWording.Outcome(Found(Options(ReshadeState.On)), true), screen.StatusLine);
        Assert.Equal(ReshadeState.On, Assert.Single(handed)!.Reshade);
    }

    // Resolution and window mode write only their own values; the selects show the profile's display.
    [AvaloniaFact]
    public void DisplayChangesWriteOnlyWhatChanged()
    {
        var screen = Open(Options());
        Assert.Equal("1920 x 1080", screen.Resolution.SelectedItem);
        Assert.Equal(GameplayWording.Fullscreen, screen.WindowMode.SelectedItem);
        Assert.Contains("-screen-width 1920", screen.FindControl<TextBlock>("ArgumentsLine")!.Text);
        var calls = new List<GraphicsArguments>();
        screen.SetGraphicsAction = wanted =>
        {
            calls.Add(wanted);
            return Found(Options(width: wanted.Width ?? 1280, height: wanted.Height ?? 720, windowed: wanted.Windowed ?? false));
        };
        screen.Resolution.SelectedIndex = 1;
        GameFilesScreenTests.Wait(screen.LastChange);
        screen.WindowMode.SelectedIndex = 0;
        GameFilesScreenTests.Wait(screen.LastChange);
        Assert.Equal([new GraphicsArguments(Path: Folder, Width: 1280, Height: 720), new GraphicsArguments(Path: Folder, Windowed: true)], calls);
        Assert.Equal(GameplayWording.Windowed, screen.WindowMode.SelectedItem);
    }

    // A refused change (the game runs) puts the shown state back and says the core's sentence.
    [AvaloniaFact]
    public void ARefusedChangePutsTheStateBack()
    {
        var screen = Open(Options(ReshadeState.Off));
        const string Refusal = "Close the game first: epic.exe is running. Nothing was changed.";
        screen.SetGraphicsAction = _ => ActionResult.Failure(ErrorCode.GameRunning, Refusal);
        screen.Reshade.IsChecked = true;
        GameFilesScreenTests.Wait(screen.LastChange);
        Assert.False(screen.Reshade.IsChecked);
        Assert.True(screen.Reshade.IsEnabled);
        Assert.Contains(Refusal, screen.StatusLine);
    }

    // A failed read shows the core's sentence and leaves every control off.
    [AvaloniaFact]
    public void AFailedReadShowsWhy()
    {
        var screen = Open(null);
        Assert.Equal("No install was found.", screen.StatusLine);
        Assert.Null(screen.Options);
        Assert.False(screen.Reshade.IsEnabled);
        Assert.False(screen.WindowMode.IsEnabled);
    }
}
