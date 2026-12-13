// FILE: launcher/App/Screens/ModsInstalledSection.axaml.cs
// WHAT: The Mods screen's load order (BUILD_PROMPT 5.4, plan D.3 to D.6): one row per mod, kept by id (grip, position, name, the kind, platform and class badges with Overrides, Needs and the other core badges, Remove, the enable switch); a drag or an arrow key on the grip reorders through launcher/App/Design/ReorderList.cs; every switch and move goes into one latest-wins save queue (mod-set with the whole list) run off the UI thread, with one "Load order saved" toast per burst that moved something and a refusal in the status line; the switches, grips and Remove wait while a game session runs.
// ROLE: Screens
// TALKS TO: launcher/App/Screens/ModsInstalledSection.axaml, launcher/App/Screens/ModsWording.cs, launcher/App/Design/ReorderList.cs, launcher/App/Design/PanelItem.cs, launcher/App/Design/SwitchControl.cs, launcher/Core/Actions/ModSelectionActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ModEntry.cs, launcher/Core/Shapes/ModBadge.cs, launcher/Core/Shapes/ModBadgeKind.cs, launcher/Core/Shapes/ProfileMod.cs, launcher/Core/Shapes/ModSelectionArguments.cs, launcher/Core/Shapes/ModClass.cs, launcher/Core/Shapes/ModPlatform.cs
// EDIT HERE: a row's parts and their order are BuildRow (the concept's renderMods); the badge tones are ToneOf; the sentences are in launcher/App/Screens/ModsWording.cs.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using EEH.Core.Actions;
using EEH.Core.Shapes;
using EEH.Launcher.Design;

namespace EEH.Launcher.Screens;

public partial class ModsInstalledSection : UserControl
{
    private static readonly TimeSpan SettleWait = TimeSpan.FromMilliseconds(120);

    private readonly Dictionary<string, (Border Row, Button Grip, TextBlock Order, TextBlock Title, WrapPanel Tags, Button Remove, SwitchControl Lever)> rows = [];
    private List<ModEntry> entries = [];
    private IReadOnlyList<ModEntry>? pending;
    private IReadOnlyList<ProfileMod>? queued;
    private bool saving;
    private bool orderMoved;
    private bool showing;
    private bool locked;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public ModsInstalledSection()
    {
        InitializeComponent();
        Rows.Moved += (_, move) => Moved(move.From, move.To, move.Keyboard);
        ShowNothing(ModsWording.NothingTitle, ModsWording.NothingLine);
    }

    // Remove on a row (the screen asks and uninstalls), and the queue drained (the screen reads mod-list again: a refused switch goes back).
    public event EventHandler<ModEntry>? RemoveChosen;

    public event EventHandler? Saved;

    // mod-set with the whole list; the headless tests replace it. It runs on a worker thread.
    public Func<ModSelectionArguments, ActionResult> SelectAction { get; set; } = arguments => ModSelectionActions.Select(arguments);

    public Action<string> ToastAction { get; set; } = _ => { };

    // The last save burst (the headless tests wait for it).
    public Task LastSave { get; private set; } = Task.CompletedTask;

    public ReorderList List => Rows;

    public IReadOnlyList<ModEntry> Entries => entries;

    public string StatusLine => OrderStatus.IsVisible ? OrderStatus.Text ?? string.Empty : string.Empty;

    public int EnabledCount => entries.Count(entry => entry.Enabled && entry.Installed);

    // A save queued or running, a drag, or a row still settling: a new mod-list waits so it never yanks a row from under the pointer.
    public bool IsBusy => saving || Rows.IsBusy;

    // While Home's game session runs (plan D.4): the switches, grips and Remove are off with the reason as their help.
    public bool IsLocked
    {
        get => locked;
        set
        {
            locked = value;
            SetEnabled();
        }
    }

    public SwitchControl? LeverOf(string id) => rows.TryGetValue(id, out var parts) ? parts.Lever : null;

    public Button? GripOf(string id) => rows.TryGetValue(id, out var parts) ? parts.Grip : null;

    public Button? RemoveOf(string id) => rows.TryGetValue(id, out var parts) ? parts.Remove : null;

    public Border? RowOf(string id) => rows.TryGetValue(id, out var parts) ? parts.Row : null;

    // The rows of mod-list, kept by id (a row's controls and focus survive); while busy the newest list waits and is shown once the rows are at rest.
    public void Show(IReadOnlyList<ModEntry> shown)
    {
        if (IsBusy)
        {
            pending = shown;
            DispatcherTimer.RunOnce(ShowPending, SettleWait);
            return;
        }
        pending = null;
        entries = [.. shown];
        foreach (string gone in rows.Keys.Where(id => entries.All(entry => entry.Id != id)).ToList())
        {
            Rows.Children.Remove(rows[gone].Row);
            rows.Remove(gone);
        }
        for (int index = 0; index < entries.Count; index++)
        {
            PlaceRow(entries[index], index);
        }
        if (entries.Count == 0)
        {
            NothingTitle.Text = ModsWording.NothingTitle;
            NothingLine.Text = ModsWording.NothingLine;
        }
        NothingRow.IsVisible = entries.Count == 0;
        SetEnabled();
    }

    private void ShowPending()
    {
        if (pending is { } waiting)
        {
            Show(waiting);
        }
    }

    // Shown instead of the rows (no install, or mod-list refused): the title and the reason.
    public void ShowNothing(string title, string line)
    {
        entries = [];
        rows.Clear();
        Rows.Children.Clear();
        NothingTitle.Text = title;
        NothingLine.Text = line;
        NothingRow.IsVisible = true;
    }

    private void PlaceRow(ModEntry entry, int index)
    {
        if (!rows.TryGetValue(entry.Id, out var parts))
        {
            parts = BuildRow(entry.Id);
            rows[entry.Id] = parts;
        }
        int at = Rows.Children.IndexOf(parts.Row);
        if (at < 0)
        {
            Rows.Children.Insert(Math.Min(index, Rows.Children.Count), parts.Row);
        }
        else if (at != index)
        {
            Rows.Children.Move(at, index);
        }
        FillRow(entry, index);
    }

    // The concept's .mod: grip, position, name over its badges, then Remove and the enable switch.
    private (Border Row, Button Grip, TextBlock Order, TextBlock Title, WrapPanel Tags, Button Remove, SwitchControl Lever) BuildRow(string id)
    {
        var grip = new Button { Content = PanelItem.Glyph(this, "IconGrip") };
        grip.Classes.Add("grip");
        var order = new TextBlock();
        order.Classes.Add("mod-order");
        var title = new TextBlock();
        title.Classes.Add("item-title");
        var tags = new WrapPanel();
        tags.Classes.Add("mod-tags");
        var words = new StackPanel { Margin = new Thickness(12, 0), VerticalAlignment = VerticalAlignment.Center };
        words.Children.AddRange([title, tags]);
        // Rust, as every control that deletes (the profiles' Delete, a repository's Remove; review finding 21); it asks first.
        Button remove = PanelItem.Action(ModsWording.RemoveLabel, string.Empty, danger: true);
        remove.Margin = new Thickness(0, 0, 12, 0);
        remove.Click += (_, _) => RemoveChosen?.Invoke(this, entries.First(entry => entry.Id == id));
        var lever = new SwitchControl();
        lever.IsCheckedChanged += (_, _) => Switched(id, lever.IsChecked == true);
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto,Auto") };
        Control[] parts = [grip, order, words, remove, lever];
        for (int column = 0; column < parts.Length; column++)
        {
            Grid.SetColumn(parts[column], column);
            parts[column].VerticalAlignment = VerticalAlignment.Center;
            grid.Children.Add(parts[column]);
        }
        var row = new Border { Child = grid };
        row.Classes.Add("mod-row");
        return (row, grip, order, title, tags, remove, lever);
    }

    // One row's words, badges, switch and names from its entry (the change handler is quiet meanwhile).
    private void FillRow(ModEntry entry, int index)
    {
        var parts = rows[entry.Id];
        parts.Order.Text = (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        parts.Title.Text = entry.Name;
        parts.Tags.Children.Clear();
        parts.Tags.Children.AddRange(BadgesOf(entry));
        showing = true;
        parts.Lever.IsChecked = entry.Enabled;
        showing = false;
        AutomationProperties.SetName(parts.Row, entry.Name);
        AutomationProperties.SetName(parts.Grip, ModsWording.GripName(entry.Name));
        AutomationProperties.SetName(parts.Lever, ModsWording.SwitchName(entry.Name));
        AutomationProperties.SetName(parts.Remove, ModsWording.RemoveName(entry.Name));
        AutomationProperties.SetHelpText(parts.Lever, entry.EnableProblem?.Message ?? string.Empty);
    }

    // The concept's tags (critique M1 order): kind, platforms, the class, then the core's badges (Overrides warn, Needs and Conflicts bad, the rest neutral).
    private static IEnumerable<Control> BadgesOf(ModEntry entry)
    {
        yield return PanelItem.Badge(ModsWording.KindText(entry.Kind), string.Empty);
        foreach (ModPlatform platform in entry.Platforms)
        {
            yield return PanelItem.Badge(ModsWording.PlatformText(platform), string.Empty);
        }
        string kind = ModsWording.ClassText(entry.Class);
        if (kind.Length > 0)
        {
            yield return PanelItem.Badge(kind, entry.Class == ModClass.GameplayModification ? "accent" : string.Empty);
        }
        foreach (ModBadge badge in entry.Badges)
        {
            yield return PanelItem.Badge(badge.Text, ToneOf(badge.Kind));
        }
    }

    private static string ToneOf(ModBadgeKind kind) => kind switch
    {
        ModBadgeKind.Overrides => "warn",
        ModBadgeKind.Needs or ModBadgeKind.Conflicts => "bad",
        _ => string.Empty,
    };

    private void SetEnabled()
    {
        foreach (ModEntry entry in entries)
        {
            var parts = rows[entry.Id];
            // A row that is not installed can still be switched off (a restored profile), never on; it has no Remove (nothing is in the store).
            parts.Lever.IsEnabled = !locked && (entry.Installed || entry.Enabled);
            parts.Grip.IsEnabled = !locked;
            parts.Remove.IsEnabled = !locked;
            parts.Remove.IsVisible = entry.Installed;
            foreach (Control part in new Control[] { parts.Grip, parts.Remove })
            {
                AutomationProperties.SetHelpText(part, locked ? ModsWording.SessionHelp : string.Empty);
            }
            AutomationProperties.SetHelpText(parts.Lever, locked ? ModsWording.SessionHelp : entry.EnableProblem?.Message ?? string.Empty);
        }
    }

    // A user's switch (not one FillRow made): the list with that mod on or off goes into the queue.
    private void Switched(string id, bool on)
    {
        int at = entries.FindIndex(entry => entry.Id == id);
        if (showing || locked || at < 0 || entries[at].Enabled == on)
        {
            return;
        }
        entries[at] = entries[at] with { Enabled = on };
        // A new change clears the line an earlier move or refusal left (review finding 19).
        Announce(string.Empty);
        Queue();
    }

    // The list already shows the new order; the entries follow, the positions are renumbered and a keyboard move is announced.
    private void Moved(int from, int to, bool keyboard)
    {
        ModEntry moving = entries[from];
        entries.RemoveAt(from);
        entries.Insert(to, moving);
        for (int index = 0; index < entries.Count; index++)
        {
            rows[entries[index].Id].Order.Text = (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        orderMoved = true;
        // A keyboard move is announced; a drag clears the line an earlier move or refusal left (review finding 19).
        Announce(keyboard ? ModsWording.MovedLine(moving.Name, to + 1, entries.Count) : string.Empty);
        Queue();
    }

    // Latest wins: a change while a save runs replaces the waiting list; one burst ends when nothing waits.
    private void Queue()
    {
        queued = entries.Select(entry => new ProfileMod(entry.Id, entry.Enabled)).ToList();
        if (!saving)
        {
            LastSave = DrainAsync();
        }
    }

    private async Task DrainAsync()
    {
        saving = true;
        (bool saved, string? problem) = (false, null);
        while (queued is { } next)
        {
            queued = null;
            var select = SelectAction;
            ActionResult result = await Task.Run(() => ActionResult.Guarded(() => select(new ModSelectionArguments(null, next)), ModsWording.StoppedSentence));
            (saved, problem) = result.Ok ? (true, null) : (saved, result.Error?.Message ?? ModsWording.NoResult);
        }
        saving = false;
        if (problem is not null)
        {
            Announce(problem);
        }
        else if (saved && orderMoved)
        {
            ToastAction(ModsWording.OrderSavedToast);
        }
        orderMoved = false;
        Saved?.Invoke(this, EventArgs.Empty);
    }

    // A polite live region, hidden while empty.
    public void Announce(string sentence)
    {
        OrderStatus.IsVisible = sentence.Length > 0;
        OrderStatus.Text = sentence;
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: launcher/App/Screens/ModsScreen.axaml.cs hosts this section, hands it mod-list's rows and listens to RemoveChosen and Saved)
}
