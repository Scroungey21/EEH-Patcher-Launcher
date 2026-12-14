// FILE: launcher/App/Screens/SettingsScreen.axaml.cs
// WHAT: The Settings screen's behaviour (BUILD_PROMPT 5.9): the Appearance segment (the stage applies the theme it raises), the "Return to launcher when the game closes" switch (on unless the user turned it off) since Phase 6, "Check mod repositories automatically" (off unless the user turned it on) and, since 2026-12-13, "Check for ReShade updates" (on unless the user turned it off; only a ReShade the launcher installed is ever checked), read from and written to the launcher's settings.json off the UI thread; a write that fails puts its switch back and says so. It hosts the launcher's own update group (2026-12-13, launcher/App/Screens/SettingsUpdateSection.axaml.cs) and reads it again with the screen.
// ROLE: Screens
// TALKS TO: launcher/App/Screens/SettingsScreen.axaml, launcher/App/Design/SegmentedControl.cs, launcher/App/Design/SwitchControl.cs, launcher/Core/Actions/PlayActions.cs, launcher/Core/Actions/RepositoryActions.cs, launcher/Core/Actions/ReshadeActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/App/Screens/SettingsUpdateSection.axaml.cs, launcher/App/Screens/SettingsUpdateSection.axaml
// EDIT HERE: the six actions are settable Funcs so the headless tests never touch settings.json; the sentences are the constants in SETUP.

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
    public const string CheckOnLine = "The launcher reads the repositories you added once when it starts. It never downloads a mod on its own.";
    public const string CheckOffLine = "The launcher reads no mod repository unless you open Browse in Mods or press Refresh.";
    public const string ReshadeCheckOnLine = "Once a day at start the launcher asks reshade.me and GitHub whether the ReShade it installed has an update. It never updates on its own.";
    public const string ReshadeCheckOffLine = "The launcher checks for ReShade updates only when you press Check for update.";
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
        RepositoryCheckSwitch.IsCheckedChanged += (_, _) => CheckChanged();
        ReshadeCheckSwitch.IsCheckedChanged += (_, _) => ReshadeCheckChanged();
    }

    // The Appearance segment the user chose ("dark", "light" or "system").
    public event EventHandler<string>? ThemeChosen;

    // The actions; the headless tests replace each one. They run on a worker thread.
    public Func<bool> ReadReturnAction { get; set; } = PlayActions.ReturnToLauncher;

    public Func<bool, ActionResult> SetReturnAction { get; set; } = PlayActions.SetReturnToLauncher;

    // Phase 6: "Check mod repositories automatically" (repositoryCheck in settings.json; null and false are off).
    public Func<bool> ReadCheckAction { get; set; } = () => RepositoryActions.List().Data?.GetValueOrDefault(RepositoryActions.AutomaticCheckKey) is true;

    public Func<bool, ActionResult> SetCheckAction { get; set; } = RepositoryActions.SetAutomaticCheck;

    // 2026-12-13: "Check for ReShade updates" (reshadeUpdateCheck in settings.json; null and true are on).
    public Func<bool> ReadReshadeCheckAction { get; set; } = ReshadeActions.UpdateCheckOn;

    public Func<bool, ActionResult> SetReshadeCheckAction { get; set; } = ReshadeActions.SetUpdateCheck;

    // The last read and the last write (the headless tests wait for them).
    public Task Loading { get; private set; } = Task.CompletedTask;

    public Task LastChange { get; private set; } = Task.CompletedTask;

    public SegmentedControl Theme => ThemeSwitch;

    public SwitchControl ReturnToLauncherSwitch => ReturnSwitch;

    public SwitchControl RepositoryCheck => RepositoryCheckSwitch;

    public SwitchControl ReshadeCheck => ReshadeCheckSwitch;

    // 2026-12-13: the launcher's own update group (its switch, row and status line are its own).
    public SettingsUpdateSection UpdateSection => UpdateGroup;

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
    public Task RefreshAsync()
    {
        _ = UpdateGroup.RefreshAsync();
        return Loading = LoadAsync();
    }

    private async Task LoadAsync()
    {
        int mine = ++loadGeneration;
        (var read, var check, var reshade) = (ReadReturnAction, ReadCheckAction, ReadReshadeCheckAction);
        (bool on, string? problem) = await Task.Run(() => Read(read, true));
        (bool checking, string? checkProblem) = await Task.Run(() => Read(check, false));
        (bool reshadeChecking, string? reshadeProblem) = await Task.Run(() => Read(reshade, true));
        if (mine == loadGeneration)
        {
            Show(ReturnSwitch, on);
            Show(RepositoryCheckSwitch, checking);
            Show(ReshadeCheckSwitch, reshadeChecking);
            string? reason = problem ?? checkProblem ?? reshadeProblem;
            Announce(reason is null ? string.Empty : string.Format(StoppedLine, reason));
        }
    }

    private static (bool On, string? Problem) Read(Func<bool> read, bool fallback)
    {
        try
        {
            return (read(), null);
        }
        catch (Exception problem)
        {
            return (fallback, problem.Message);
        }
    }

    // A switch set from settings.json, its change handler quiet meanwhile.
    private void Show(SwitchControl lever, bool on)
    {
        showing = true;
        lever.IsChecked = on;
        showing = false;
    }

    private void ReturnChanged()
    {
        if (!showing)
        {
            LastChange = WriteAsync(ReturnSwitch.IsChecked == true);
        }
    }

    private void CheckChanged()
    {
        if (!showing)
        {
            bool on = RepositoryCheckSwitch.IsChecked == true;
            LastChange = WriteAsync(RepositoryCheckSwitch, () => SetCheckAction(on), on ? CheckOnLine : CheckOffLine);
        }
    }

    private void ReshadeCheckChanged()
    {
        if (!showing)
        {
            bool on = ReshadeCheckSwitch.IsChecked == true;
            LastChange = WriteAsync(ReshadeCheckSwitch, () => SetReshadeCheckAction(on), on ? ReshadeCheckOnLine : ReshadeCheckOffLine);
        }
    }

    // One write at a time per switch: it is off meanwhile; a failure puts it back.
    private Task WriteAsync(bool on) => WriteAsync(ReturnSwitch, () => SetReturnAction(on), on ? ReturnOnLine : ReturnOffLine);

    private async Task WriteAsync(SwitchControl lever, Func<ActionResult> write, string done)
    {
        bool on = lever.IsChecked == true;
        lever.IsEnabled = false;
        ActionResult result = await Task.Run(() => ActionResult.Guarded(write, problem => problem));
        lever.IsEnabled = true;
        if (!result.Ok)
        {
            Show(lever, !on);
        }
        Announce(result.Ok ? done : string.Format(StoppedLine, result.Error?.Message));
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
