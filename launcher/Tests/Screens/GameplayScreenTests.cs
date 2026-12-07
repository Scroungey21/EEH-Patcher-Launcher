// FILE: launcher/Tests/Screens/GameplayScreenTests.cs
// WHAT: Headless tests of the Gameplay and graphics screen with stubbed launch-options and graphics-set actions (no install, profile or d3d9.dll is ever touched): no install says to choose one with every control off, the Locked-on rows with their badge, built-in line and switches nobody can move, the empty-list row, Faithful shown with the one-paragraph ISS-005 note while rows are locked and Custom only for an optional change switched on, the ReShade switch showing the folder's state and off for not installed and conflict, a ReShade, resolution or window change calling graphics-set on the install with only what changed, a refused change putting the shown state back with the core's sentence, and the mode handed to Home.
// ROLE: Tests
// TALKS TO: launcher/App/Screens/GameplayScreen.axaml, launcher/App/Screens/GameplayScreen.axaml.cs, launcher/App/Screens/GameplayWording.cs, launcher/App/Design/SwitchControl.cs, launcher/App/Design/Spring.cs, launcher/Tests/Screens/GameFilesScreenTests.cs, launcher/Core/Actions/LaunchOptionsActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/LaunchOptions.cs, launcher/Core/Shapes/GameplayEntry.cs, launcher/Core/Shapes/ReshadeState.cs, launcher/Core/Shapes/ProfileDisplay.cs, launcher/Core/Shapes/DisplayResolution.cs, launcher/Core/Shapes/GraphicsArguments.cs, launcher/Core/Rules/GameplayRules.cs
// EDIT HERE: Options builds the launch options a test needs (two locked Gameplay rows, one Comfort row, ReShade off, 1920 x 1080 fullscreen).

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

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // Reading answers "no options" and graphics-set fails the test, unless a test opts in.
    public static void StubActions(GameplayScreen screen)
    {
        screen.ReadAction = _ => ActionResult.Failure(ErrorCode.InstallNotFound, "No install was found.");
        screen.SetGraphicsAction = _ => throw new Xunit.Sdk.XunitException("graphics-set was not stubbed");
    }

    public static LaunchOptions Options(ReshadeState reshade = ReshadeState.Off, bool windowed = false, int width = 1920, int height = 1080,
        IReadOnlyList<GameplayEntry>? gameplay = null, IReadOnlyList<GameplayEntry>? comfort = null)
    {
        IReadOnlyList<GameplayEntry> rows = gameplay ?? [Companions, Heroes];
        IReadOnlyList<GameplayEntry> quality = comfort ?? [Tutorial];
        return new LaunchOptions("main", GameplayRules.ModeOf(rows), GameplayRules.FaithfulAvailable(rows), rows, quality, reshade, reshade == ReshadeState.On,
            new ProfileDisplay(width, height, windowed), [Full, Small], ["-screen-fullscreen", windowed ? "0" : "1", "-screen-width", $"{width}", "-screen-height", $"{height}"]);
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

    // The patch_classes lists: each row has its title, "<patch>, built in", the Locked on badge and a switch shown on that nobody can move; the mode is
    // Faithful (locked rows are not a choice) with its line and the one-paragraph ISS-005 note (bold lead-in, then the sentence), as in the concept.
    [AvaloniaFact]
    public void LockedRowsShowTheirBadgeAndFaithfulCarriesTheIss005Note()
    {
        var screen = Open(Options());
        Assert.Equal(GameplayWording.FaithfulKey, screen.Mode.SelectedKey);
        Assert.True(screen.Mode.IsSegmentEnabled(GameplayWording.FaithfulKey));
        Assert.False(screen.Mode.IsSegmentEnabled(GameplayWording.CustomKey));
        Assert.Equal(GameplayWording.FaithfulLine, screen.FindControl<TextBlock>("ModeLine")!.Text);
        Assert.True(screen.FindControl<Border>("LockedNote")!.IsVisible);
        var runs = screen.FindControl<TextBlock>("LockedText")!.Inlines!.OfType<Run>().ToList();
        Assert.Equal([GameplayWording.LockedLead, " " + GameplayWording.LockedText], runs.Select(run => run.Text));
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

    // A plain install (no patch_classes entries): the empty-state row, Faithful available and chosen, the locked note hidden.
    [AvaloniaFact]
    public void EmptyListsShowTheNothingListedRow()
    {
        var screen = Open(Options(gameplay: [], comfort: []));
        Assert.Contains(GameplayWording.NothingTitle, Texts(screen.GameplayRows));
        Assert.Contains(GameplayWording.NothingTitle, Texts(screen.ComfortRows));
        Assert.Empty(Levers(screen.GameplayRows));
        Assert.Equal(GameplayWording.FaithfulKey, screen.Mode.SelectedKey);
        Assert.True(screen.Mode.IsSegmentEnabled(GameplayWording.FaithfulKey));
        Assert.False(screen.Mode.IsSegmentEnabled(GameplayWording.CustomKey));
        Assert.False(screen.FindControl<Border>("LockedNote")!.IsVisible);
    }

    // A profile that switched on an optional gameplay change is Custom: Custom chosen with its line, Faithful not offered (no action stores a mode until Phase 5).
    [AvaloniaFact]
    public void AnOptionalChangeSwitchedOnShowsCustom()
    {
        var optional = new GameplayEntry("optional_change", "gameplay_modification", "optional_change", true, false, null);
        var screen = Open(Options(gameplay: [optional], comfort: []));
        Assert.Equal(GameplayWording.CustomKey, screen.Mode.SelectedKey);
        Assert.True(screen.Mode.IsSegmentEnabled(GameplayWording.CustomKey));
        Assert.False(screen.Mode.IsSegmentEnabled(GameplayWording.FaithfulKey));
        Assert.Equal(GameplayWording.CustomLine, screen.FindControl<TextBlock>("ModeLine")!.Text);
        Assert.False(screen.FindControl<Border>("LockedNote")!.IsVisible);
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
