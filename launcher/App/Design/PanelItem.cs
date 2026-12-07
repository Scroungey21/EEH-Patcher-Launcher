// FILE: launcher/App/Design/PanelItem.cs
// WHAT: Builds the concept's list primitives in code for rows that come from data: an item row (an optional lead icon or portrait, the title and its line, an optional right side), a row button (.btn, .btn-danger), a badge, an icon glyph that follows its resource, an icon tile (.ico with a tone), a hero portrait disc (.portrait), and from Phase 9a a choice row (RadioButton.choice) with its one-Tab-stop group and arrow keys, and a .note.warn for a sentence from data; the look is in launcher/App/Design/PanelStyles.axaml.
// ROLE: Design
// TALKS TO: launcher/App/Design/IconGlyph.cs
// EDIT HERE: a row's title and line classes (item-title, item-sub) and the portrait's 82 % hero share are here; everything visual is a style class.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace EEH.Launcher.Design;

public static class PanelItem
{
    private const double PortraitShare = 0.82;
    private const double WordsGap = 12;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The concept's itemRow: the lead on the left, the right side on the right, the title and its line in between.
    public static Border Build(Control? lead, string title, string line, Control? right)
    {
        var heading = new TextBlock { Text = title };
        heading.Classes.Add("item-title");
        var sub = new TextBlock { Text = line };
        sub.Classes.Add("item-sub");
        var words = new StackPanel { Margin = new Thickness(lead is null ? 0 : WordsGap, 0, right is null ? 0 : WordsGap, 0), VerticalAlignment = VerticalAlignment.Center };
        words.Children.AddRange([heading, sub]);
        // Three columns in reading order (lead, words, right), so a screen reader and Tab meet them as the eye does.
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        foreach ((Control? part, int column) in new[] { (lead, 0), (words, 1), (right, 2) })
        {
            if (part is not null)
            {
                Grid.SetColumn(part, column);
                part.VerticalAlignment = VerticalAlignment.Center;
                grid.Children.Add(part);
            }
        }
        var row = new Border { Child = grid };
        row.Classes.Add("item");
        return row;
    }

    // A row button; name is what a screen reader hears ("Delete Main"), since the visible word alone repeats on every row.
    public static Button Action(string label, string name, bool danger)
    {
        var button = new Button { Content = label };
        button.Classes.Add("btn");
        button.Classes.Set("btn-danger", danger);
        AutomationProperties.SetName(button, name);
        return button;
    }

    // tone: "ok", "warn", "bad" or "accent" (the concept's badge colours).
    public static Border Badge(string text, string tone)
    {
        var badge = new Border { Child = new TextBlock { Text = text } };
        badge.Classes.AddRange(["badge", tone]);
        return badge;
    }

    // A neutral badge led by an icon (the concept's "Locked on" with its lock); key is an icon resource found from host.
    public static Border IconBadge(Control host, string key, string text)
    {
        var words = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        words.Children.AddRange([Glyph(host, key), new TextBlock { Text = text }]);
        var badge = new Border { Child = words };
        badge.Classes.Add("badge");
        return badge;
    }

    // An icon glyph for resource key of launcher/App/Design/Icons.axaml: found from host now, or, when host is not in a tree yet (a row built before its
    // section is shown), from the glyph itself once it joins one, so a row built early never keeps an empty icon plate.
    public static IconGlyph Glyph(Control host, string key)
    {
        var glyph = new IconGlyph { Data = host.FindResource(key) as Geometry };
        glyph.AttachedToLogicalTree += (_, _) => glyph.Data ??= glyph.FindResource(key) as Geometry;
        return glyph;
    }

    // key: an icon resource of launcher/App/Design/Icons.axaml, found from host (see Glyph); tone: null, "ok", "warn" or "bad".
    public static Border Icon(Control host, string key, string? tone)
    {
        var icon = new Border { Child = Glyph(host, key) };
        icon.Classes.Add("ico");
        if (tone is not null)
        {
            icon.Classes.Add(tone);
        }
        return icon;
    }

    // A choice row (RadioButton.choice, Phase 9a): the title and its line, named for UI Automation by the title with the line as help.
    public static RadioButton Choice(string group, string title, string line)
    {
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var heading = new TextBlock { Text = title };
        heading.Classes.Add("item-title");
        var sub = new TextBlock { Text = line };
        sub.Classes.Add("item-sub");
        words.Children.AddRange([heading, sub]);
        var row = new RadioButton { GroupName = group, Content = words };
        row.Classes.Add("choice");
        AutomationProperties.SetName(row, title);
        AutomationProperties.SetHelpText(row, line);
        return row;
    }

    // A group of choice rows is one Tab stop, the Windows radio convention: only its chosen row takes Tab (chosen: the row just checked, since the group
    // unchecks the old row only after the new one's IsCheckedChanged; else the checked row; with none, the first row that is on). The sheet's own Tab
    // order reads IsTabStop, so this holds inside it too.
    public static void RoveTabStop(Panel list, RadioButton? chosen = null)
    {
        List<RadioButton> rows = list.Children.OfType<RadioButton>().ToList();
        RadioButton? stop = chosen ?? rows.FirstOrDefault(row => row.IsChecked == true) ?? rows.FirstOrDefault(row => row.IsEnabled);
        rows.ForEach(row => KeyboardNavigation.SetIsTabStop(row, ReferenceEquals(row, stop)));
    }

    // Up and Down (Left and Right too) in a group of choice rows move to the next row that is on (wrapping), focus it and choose it.
    public static void MoveChoice(Panel list, KeyEventArgs arguments)
    {
        int step = arguments.Key is Key.Down or Key.Right ? 1 : arguments.Key is Key.Up or Key.Left ? -1 : 0;
        List<RadioButton> rows = list.Children.OfType<RadioButton>().Where(row => row.IsEffectivelyEnabled).ToList();
        int at = rows.FindIndex(row => row.IsFocused);
        if (step == 0 || at < 0 || rows.Count < 2)
        {
            return;
        }
        RadioButton next = rows[(at + step + rows.Count) % rows.Count];
        next.IsChecked = true;
        next.Focus(NavigationMethod.Directional);
        arguments.Handled = true;
    }

    // The concept's .note.warn for one sentence that comes from data (an import warning): the alert icon, then the words; named by the words.
    public static Border WarningNote(Control host, string message)
    {
        IconGlyph icon = Glyph(host, "IconAlert");
        icon.Width = 16;
        icon.Height = 16;
        icon.VerticalAlignment = VerticalAlignment.Top;
        icon.Margin = new Thickness(0, 2, 12, 0);
        DockPanel.SetDock(icon, Dock.Left);
        var line = new DockPanel();
        line.Children.AddRange([icon, new TextBlock { Text = message }]);
        var note = new Border { Child = line };
        note.Classes.AddRange(["note", "warn"]);
        AutomationProperties.SetName(note, message);
        return note;
    }

    // The concept's .portrait: a disc on the strong fill with a stone ring, the hero at 82 % of it; the plain disc without art.
    public static Border Portrait(IImage? picture, double size)
    {
        var disc = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 2) };
        disc.Classes.Add("portrait");
        if (picture is not null)
        {
            disc.Child = new Image { Source = picture, Width = size * PortraitShare, Height = size * PortraitShare, Stretch = Stretch.Uniform };
        }
        return disc;
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: the Saves screen and its sections, and Home's Android import section, call these)
}
