// FILE: launcher/App/Design/PanelItem.cs
// WHAT: Builds the concept's list primitives in code for rows that come from data: an item row (an optional lead icon or portrait, the title and its line, an optional right side), a row button (.btn, .btn-danger), a badge, an icon tile (.ico with a tone) and a hero portrait disc (.portrait); the look is in launcher/App/Design/PanelStyles.axaml.
// ROLE: Design
// TALKS TO: launcher/App/Design/IconGlyph.cs
// EDIT HERE: a row's title and line classes (item-title, item-sub) and the portrait's 82 % hero share are here; everything visual is a style class.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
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
        words.Children.AddRange([new IconGlyph { Data = host.FindResource(key) as Geometry }, new TextBlock { Text = text }]);
        var badge = new Border { Child = words };
        badge.Classes.Add("badge");
        return badge;
    }
    // key: an icon resource of launcher/App/Design/Icons.axaml, found from host; tone: null, "ok", "warn" or "bad".
    public static Border Icon(Control host, string key, string? tone)
    {
        var icon = new Border { Child = new IconGlyph { Data = host.FindResource(key) as Geometry } };
        icon.Classes.Add("ico");
        if (tone is not null)
        {
            icon.Classes.Add(tone);
        }
        return icon;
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
    // (none: the Saves screen and its sections call these)
}
