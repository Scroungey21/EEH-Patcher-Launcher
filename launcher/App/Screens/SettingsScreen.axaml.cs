// FILE: launcher/App/Screens/SettingsScreen.axaml.cs
// WHAT: The Settings screen's behaviour (BUILD_PROMPT 5.9): the Appearance segment (the stage applies the theme it raises) and the "Return to launcher when the game closes" switch, read from and written to the launcher's settings.json off the UI thread (on unless the user turned it off); a write that fails puts the switch back and says so.
// ROLE: Screens
// TALKS TO: launcher/App/Screens/SettingsScreen.axaml, launcher/App/Design/SegmentedControl.cs, launcher/App/Design/SwitchControl.cs, launcher/Core/Actions/PlayActions.cs, launcher/Core/Shapes/ActionResult.cs
// EDIT HERE: the two actions are settable Funcs so the headless tests never touch settings.json; the sentences are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia.Controls;
using EEH.Core.Actions;
using EEH.Core.Shapes;
using EEH.Launcher.Design;

namespace EEH.Launcher.Screens;

public partial class SettingsScreen : UserControl
{
    // The Appearance choices (settings and the stage share these keys; the stage applies the theme).
    public const string DarkKey = "dark";
    public const string LightKey = "light";
    public const string SystemKey = "system";
    public const string ReturnOnLine = "The launcher comes to the front when the game closes.";
    public const string ReturnOffLine = "The launcher stays where it is when the game closes; the summary still shows on Home.";
    private const string StoppedLine = "The setting could not be read or saved: {0}";

    private bool showing;
    private int loadGeneration;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public SettingsScreen()
    {
        InitializeComponent();
        ThemeSwitch.AddSegment(DarkKey, "Dark", null);
        ThemeSwitch.AddSegment(LightKey, "Light", null);
        ThemeSwitch.AddSegment(SystemKey, "System", null);
        ThemeSwitch.SelectionChanged += (_, key) => ThemeChosen?.Invoke(this, key);
        ReturnSwitch.IsCheckedChanged += (_, _) => ReturnChanged();
    }

    // The Appearance segment the user chose ("dark", "light" or "system").
    public event EventHandler<string>? ThemeChosen;

    // The actions; the headless tests replace each one. They run on a worker thread.
    public Func<bool> ReadReturnAction { get; set; } = PlayActions.ReturnToLauncher;

    public Func<bool, ActionResult> SetReturnAction { get; set; } = PlayActions.SetReturnToLauncher;

    // The last read and the last write (the headless tests wait for them).
    public Task Loading { get; private set; } = Task.CompletedTask;

    public Task LastChange { get; private set; } = Task.CompletedTask;

    public SegmentedControl Theme => ThemeSwitch;

    public SwitchControl ReturnToLauncherSwitch => ReturnSwitch;

    // What the stage does when a game session ends (BUILD_PROMPT 5.9, on by default).
    public bool ReturnToLauncher => ReturnSwitch.IsChecked == true;

    public string StatusLine => SettingsStatus.Text ?? string.Empty;

    // The stage's theme, shown on the segment without raising ThemeChosen again.
    public void ShowTheme(string key)
    {
        if (ThemeSwitch.SelectedKey != key)
        {
            ThemeSwitch.Choose(key);
        }
    }

    // Reads settings.json (start-up and when the screen opens); only the newest read is shown.
    public Task RefreshAsync() => Loading = LoadAsync();

    private async Task LoadAsync()
    {
        int mine = ++loadGeneration;
        var read = ReadReturnAction;
        (bool on, string? problem) = await Task.Run(() => Read(read));
        if (mine == loadGeneration)
        {
            ShowReturn(on);
            Announce(problem is null ? string.Empty : string.Format(StoppedLine, problem));
        }
    }

    private static (bool On, string? Problem) Read(Func<bool> read)
    {
        try
        {
            return (read(), null);
        }
        catch (Exception problem)
        {
            return (true, problem.Message);
        }
    }

    private void ShowReturn(bool on)
    {
        showing = true;
        ReturnSwitch.IsChecked = on;
        showing = false;
    }

    private void ReturnChanged()
    {
        if (!showing)
        {
            LastChange = WriteAsync(ReturnSwitch.IsChecked == true);
        }
    }

    // One write at a time: the switch is off meanwhile; a failure puts it back.
    private async Task WriteAsync(bool on)
    {
        ReturnSwitch.IsEnabled = false;
        var write = SetReturnAction;
        ActionResult result = await Task.Run(() => ActionResult.Guarded(() => write(on), problem => problem));
        ReturnSwitch.IsEnabled = true;
        if (!result.Ok)
        {
            ShowReturn(!on);
        }
        Announce(result.Ok ? on ? ReturnOnLine : ReturnOffLine : string.Format(StoppedLine, result.Error?.Message));
    }

    // A polite live region, hidden while empty.
    private void Announce(string sentence)
    {
        SettingsStatus.IsVisible = sentence.Length > 0;
        SettingsStatus.Text = sentence;
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: the stage, launcher/App/MainWindow.axaml.cs, hosts this screen, applies the theme it raises and asks ReturnToLauncher when a session ends)
}
