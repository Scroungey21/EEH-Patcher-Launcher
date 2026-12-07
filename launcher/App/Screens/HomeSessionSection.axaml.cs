// FILE: launcher/App/Screens/HomeSessionSection.axaml.cs
// WHAT: Home's session card behaviour (BUILD_PROMPT 5.1): shows the step words while Play prepares, then the live timer (counted from the moment the game runs, refreshed four times a second) with "Playing. The launcher comes back when the game closes." and Force quit; Force quit is offered only while the game runs and raises one event (Home asks the sheet and owns the session).
// ROLE: Screens
// TALKS TO: launcher/App/Screens/HomeSessionSection.axaml, launcher/App/Screens/HomeSessionWording.cs
// EDIT HERE: the refresh interval is in SETUP; Clock is settable so the headless tests read a fixed timer text.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Threading;

namespace EEH.Launcher.Screens;

public partial class HomeSessionSection : UserControl
{
    private static readonly TimeSpan Refresh = TimeSpan.FromMilliseconds(250);

    private readonly DispatcherTimer ticker = new() { Interval = Refresh };
    private DateTimeOffset? runningSince;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public HomeSessionSection()
    {
        InitializeComponent();
        ticker.Tick += (_, _) => Tick();
        ForceQuitButton.Click += (_, _) => ForceQuitChosen?.Invoke(this, EventArgs.Empty);
        ShowStarting(HomeSessionWording.StartingLine);
    }

    // Raised by the Force quit button (only while the game runs); Home asks first.
    public event EventHandler? ForceQuitChosen;

    // The time the timer counts from; the headless tests replace it.
    public Func<DateTimeOffset> Clock { get; set; } = () => DateTimeOffset.UtcNow;

    public string TimerText => SessionTimer.Text ?? string.Empty;

    public string LineText => SessionLine.Text ?? string.Empty;

    public Button ForceQuit => ForceQuitButton;

    public bool IsTicking => ticker.IsEnabled;

    // Before the game runs: the step words, the timer at 0:00, Force quit off with the reason.
    public void ShowStarting(string line)
    {
        runningSince = null;
        ticker.Stop();
        SessionTimer.Text = HomeSessionWording.TimerText(TimeSpan.Zero);
        SessionLine.Text = line;
        SetForceQuit(false, HomeSessionWording.ForceQuitWaitHelp);
    }

    // The game runs: the timer counts from now, Force quit is offered.
    public void ShowRunning()
    {
        runningSince = Clock();
        SessionLine.Text = HomeSessionWording.RunningLine;
        SetForceQuit(true, null);
        Tick();
        ticker.Start();
    }

    // A confirmed Force quit is under way: the timer keeps counting until the game is gone, the button is off.
    public void ShowForcing()
    {
        SessionLine.Text = HomeSessionWording.ForcingLine;
        SetForceQuit(false, HomeSessionWording.ForcingLine);
    }

    // The session ended: the timer stops (Home hides the card).
    public void Stop()
    {
        ticker.Stop();
        runningSince = null;
    }

    // One refresh of the timer text from the clock.
    public void Tick()
    {
        if (runningSince is DateTimeOffset since)
        {
            SessionTimer.Text = HomeSessionWording.TimerText(Clock() - since);
        }
    }

    private void SetForceQuit(bool enabled, string? help)
    {
        ForceQuitButton.IsEnabled = enabled;
        AutomationProperties.SetHelpText(ForceQuitButton, help);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: launcher/App/Screens/HomeScreen.axaml.cs hosts the card and calls ShowStarting, ShowRunning, ShowForcing and Stop)
}
