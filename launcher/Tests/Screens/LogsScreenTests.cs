// FILE: launcher/Tests/Screens/LogsScreenTests.cs
// WHAT: Headless tests of the Logs screen with a stubbed log reader (no real files): the lines and the status line, the filter keeping matching lines with their matches highlighted and counted, the "no matches" and "no log" states, the source switch reading the chosen log, and the keyboard path to each control.
// ROLE: Tests
// TALKS TO: launcher/App/Screens/LogsScreen.axaml, launcher/App/Screens/LogsScreen.axaml.cs, launcher/App/Design/SegmentedControl.cs, launcher/Core/Actions/LogsActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/LogContent.cs, launcher/Core/Shapes/LogLine.cs, launcher/Core/Shapes/LogLineKind.cs, launcher/Core/Shapes/LogSource.cs, launcher/Tests/Screens/GameFilesScreenTests.cs, launcher/App/Design/Spring.cs
// EDIT HERE: Open folder and Copy are never clicked here (one would start Explorer, the other write the real clipboard).

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using EEH.Core.Actions;
using EEH.Core.Shapes;
using EEH.Launcher.Design;
using EEH.Launcher.Screens;
using Xunit;

namespace EEH.Tests;

public sealed class LogsScreenTests
{
    private const string GamePath = "H:\\game\\epic_Data\\output_log.txt";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    private static ActionResult Log(LogSource source, bool exists, params string[] lines) =>
        ActionResult.Success(new Dictionary<string, object?>
        {
            [LogsActions.LogKey] = new LogContent(source, GamePath, exists, false, lines.Select(text => new LogLine(LogLineKind.Plain, text)).ToList()),
        });

    private static (Window Window, LogsScreen Screen) Open(Func<LogSource, string?, ActionResult> read)
    {
        var screen = new LogsScreen { ReadLogAction = read };
        var window = new Window { Width = 1080, Height = 900, Content = screen };
        Spring.SetReducedMotion(window, true);
        window.Show();
        screen.Show("H:\\game");
        GameFilesScreenTests.Wait(screen.RefreshAsync());
        return (window, screen);
    }

    private static T Named<T>(LogsScreen screen, string name) where T : Control =>
        screen.FindControl<T>(name) ?? throw new Xunit.Sdk.XunitException($"Logs has no {typeof(T).Name} named {name}");

    private static string Status(LogsScreen screen) => Named<TextBlock>(screen, "LogStatus").Text ?? string.Empty;

    private static string Painted(LogsScreen screen) =>
        string.Concat(Named<SelectableTextBlock>(screen, "LogText").Inlines!.Select(inline => inline is Run run ? run.Text : "\n"));

    // ===== 3. RUN: what executes when this file is used =====
    [AvaloniaFact]
    public void ShowsTheLinesOfTheReadLogAndWhereItCameFrom()
    {
        var (_, screen) = Open((source, _) => Log(source, true, "Initialize engine version: 4.6.3f1", "[NetGuard] blocked one"));
        Assert.Equal(LogSource.Game, screen.Source);
        Assert.Equal(2, screen.ShownLines.Count);
        Assert.Equal("Initialize engine version: 4.6.3f1\n[NetGuard] blocked one", Painted(screen));
        Assert.Equal($"2 lines from {GamePath}", Status(screen));
        Assert.Equal(0, screen.HighlightCount);
    }

    [AvaloniaFact]
    public void TheFilterKeepsMatchingLinesHighlightsAndCountsTheMatches()
    {
        var (_, screen) = Open((source, _) => Log(source, true, "[NetGuard] blocked one", "nothing here", "Blocked twice, BLOCKED"));
        Named<TextBox>(screen, "FilterBox").Text = "blocked";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["[NetGuard] blocked one", "Blocked twice, BLOCKED"], screen.ShownLines.Select(line => line.Text));
        Assert.Equal(3, screen.HighlightCount);
        Assert.Equal("2 of 3 lines match", Status(screen));
        Named<TextBox>(screen, "FilterBox").Text = "zzz";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(LogsScreen.NoMatches, Painted(screen));
        Assert.Equal("0 of 3 lines match", Status(screen));
        Assert.Equal(0, screen.HighlightCount);
    }

    [AvaloniaFact]
    public void AMissingLogSaysSoAndWhereItWouldBe()
    {
        var (_, screen) = Open((source, _) => Log(source, false));
        Assert.Equal(LogsScreen.NoLog, Painted(screen));
        Assert.Equal($"Expected at {GamePath}", Status(screen));
    }

    [AvaloniaFact]
    public void TheSourceSwitchReadsTheChosenLog()
    {
        var asked = new List<LogSource>();
        var (_, screen) = Open((source, _) =>
        {
            lock (asked)
            {
                asked.Add(source);
            }
            return Log(source, true, $"a {source} line");
        });
        Named<SegmentedControl>(screen, "SourceSwitch").Choose("patcher");
        DateTime limit = DateTime.UtcNow.AddSeconds(10);
        while (Painted(screen) != "a Patcher line" && DateTime.UtcNow < limit)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(5);
        }
        Assert.Equal(LogSource.Patcher, screen.Source);
        Assert.Equal([LogSource.Game, LogSource.Patcher], asked);
        Assert.Equal("a Patcher line", Painted(screen));
    }

    // UI Automation names the log view "Log lines" (the concept's aria-label), not by its whole text; the status line is a polite live region.
    [AvaloniaFact]
    public void TheLogViewIsNamedLogLinesNotByItsText()
    {
        var (_, screen) = Open((source, _) => Log(source, true, "[patch] Connection.HaveInternetConnection -> true", "[report] 81 applied, 1 no-op, 0 failed"));
        AutomationPeer peer = ControlAutomationPeer.CreatePeerForElement(Named<SelectableTextBlock>(screen, "LogText"));
        Assert.Equal("Log lines", peer.GetName());
        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(Named<TextBlock>(screen, "LogStatus")));
    }

    // Each source segment is a toggle for UI Automation, on only while chosen (the concept's aria-pressed); choosing the chosen one keeps it on.
    [AvaloniaFact]
    public void TheSourceSegmentsReportWhichOneIsChosen()
    {
        var (_, screen) = Open((source, _) => Log(source, true, "one line"));
        var sourceSwitch = Named<SegmentedControl>(screen, "SourceSwitch");
        List<ToggleState> States() => sourceSwitch.GetLogicalDescendants().OfType<ToggleButton>()
            .Select(segment => ((IToggleProvider)ControlAutomationPeer.CreatePeerForElement(segment)).ToggleState).ToList();
        Assert.Equal([ToggleState.On, ToggleState.Off, ToggleState.Off], States());
        sourceSwitch.Choose("launcher");
        Assert.Equal([ToggleState.Off, ToggleState.On, ToggleState.Off], States());
        ToggleButton launcher = sourceSwitch.GetLogicalDescendants().OfType<ToggleButton>().ElementAt(1);
        launcher.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        ((IToggleProvider)ControlAutomationPeer.CreatePeerForElement(launcher)).Toggle();
        Assert.Equal([ToggleState.Off, ToggleState.On, ToggleState.Off], States());
        Assert.Equal("launcher", sourceSwitch.SelectedKey);
    }

    // Tab walks the three sources, the filter, Copy, Open folder and the log lines, in reading order.
    [AvaloniaFact]
    public void TabReachesEachControlInOrder()
    {
        var (window, screen) = Open((source, _) => Log(source, true, "one line"));
        var segments = Named<SegmentedControl>(screen, "SourceSwitch").GetLogicalDescendants().OfType<Button>().Cast<object?>();
        var expected = segments.Concat(new object?[]
        {
            Named<TextBox>(screen, "FilterBox"), Named<Button>(screen, "CopyButton"), Named<Button>(screen, "OpenFolderButton"), Named<SelectableTextBlock>(screen, "LogText"),
        }).ToList();
        Assert.Equal(7, expected.Count);
        var reached = new List<object?>();
        for (int press = 0; press < expected.Count; press++)
        {
            window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            reached.Add(window.FocusManager?.GetFocusedElement());
        }
        Assert.Equal(expected, reached);
        Assert.True(Named<Border>(screen, "LogFocusRing").IsVisible);
    }
}
