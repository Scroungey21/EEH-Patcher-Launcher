// FILE: launcher/App/Design/NavRail.axaml.cs
// WHAT: The nav rail's behaviour: which item is selected, the teal disc springing sideways to it, and the name tag following hover and keyboard focus and resting under the selected item (the concept's moveIndicator, placeTag, restTag); Phase 6: the rust count badge of an item that has one (Mods: the enabled mods), hidden at 0.
// ROLE: Design
// TALKS TO: launcher/App/Design/NavRail.axaml, launcher/App/Design/GlassSurface.cs, launcher/App/Design/IconGlyph.cs, launcher/App/Design/NameTag.cs, launcher/App/Design/Spring.cs
// EDIT HERE: TagMinimumLeft is the concept's TAG_MIN_X; the item list itself is in launcher/App/Design/NavRail.axaml.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace EEH.Launcher.Design;

public partial class NavRail : UserControl
{
    public const string HomeKey = "home";
    public const string ModsKey = "mods";
    private const double TagMinimumLeft = -16;
    private const string SelectedClass = "selected";
    private const string CountClass = "rail-count";

    private readonly Spring indicator;
    private Button? selected;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public NavRail()
    {
        InitializeComponent();
        var slide = (TranslateTransform)Indicator.RenderTransform!;
        indicator = new Spring(Indicator, 0, left => slide.X = left);
        foreach (var item in ItemButtons)
        {
            item.Click += OnItemClick;
            item.PointerEntered += (_, _) => PlaceTag(item);
            item.GotFocus += OnItemFocused;
        }
        Capsule.PointerExited += (_, _) => RestTag();
        Items.LostFocus += (_, _) => Dispatcher.UIThread.Post(RestTagUnlessFocused);
        selected = FindItem(HomeKey);
        selected?.Classes.Add(SelectedClass);
        Loaded += (_, _) => Dispatcher.UIThread.Post(PlaceFirstFrame, DispatcherPriority.Background);
    }

    // Raised when the user picks an item; the stage decides what opens and then calls Select.
    public event EventHandler<string>? ItemChosen;

    public string SelectedKey => selected?.Tag as string ?? HomeKey;

    public string NameTagText => ItemName.Text;

    // Where the tag is heading (its spring target) and its width, in the rail's coordinates.
    public double NameTagLeft => ItemName.Left;

    public double NameTagWidth => ItemName.ShownWidth;

    public double MinimumTagLeft => TagMinimumLeft;

    public IEnumerable<Button> ItemButtons => Items.Children.OfType<Button>();

    public Button? FindItem(string key) => ItemButtons.FirstOrDefault(item => item.Tag as string == key);

    public string NameOf(string key) => FindItem(key) is Button item ? AutomationProperties.GetName(item) ?? key : key;

    public void Select(string key)
    {
        var item = FindItem(key);
        if (item is null)
        {
            return;
        }
        selected?.Classes.Remove(SelectedClass);
        selected = item;
        item.Classes.Add(SelectedClass);
        indicator.To(item.Bounds.X);
        RestTag();
    }

    // Phase 6, the concept's .rail .count: the number on an item that has a count badge (Mods: the enabled mods), hidden at 0; a screen reader hears it as
    // the item's help ("2 mods on"), the item's name stays as it is.
    public void SetCount(string key, int count)
    {
        if (FindItem(key) is not Button item || CountOf(item) is not Border badge || badge.Child is not TextBlock number)
        {
            return;
        }
        badge.IsVisible = count > 0;
        number.Text = count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        AutomationProperties.SetHelpText(item, count > 0 ? $"{count} {(count == 1 ? "mod" : "mods")} on" : string.Empty);
    }

    // The count an item shows now (0 while hidden or when it has no badge).
    public int ShownCount(string key) =>
        FindItem(key) is Button item && CountOf(item) is { IsVisible: true, Child: TextBlock number } && int.TryParse(number.Text, out int count) ? count : 0;

    private static Border? CountOf(Button item) => item.GetLogicalDescendants().OfType<Border>().FirstOrDefault(border => border.Classes.Contains(CountClass));

    public void SetHomePortrait(Bitmap? portrait)
    {
        HomePortrait.Source = portrait;
        HomePortrait.IsVisible = portrait is not null;
        HomeGlyph.IsVisible = portrait is null;
    }

    private void PlaceTag(Button item)
    {
        var centre = Items.TranslatePoint(new Point(item.Bounds.X + item.Bounds.Width / 2, 0), this);
        ItemName.ShowAt(AutomationProperties.GetName(item) ?? string.Empty, centre?.X ?? 0, TagMinimumLeft);
    }

    private void RestTag()
    {
        if (selected is not null)
        {
            PlaceTag(selected);
        }
    }

    private void RestTagUnlessFocused()
    {
        if (!Items.IsKeyboardFocusWithin)
        {
            RestTag();
        }
    }

    // The selected item's name shows from the first frame, centred under it, not only after the first hover.
    private void PlaceFirstFrame()
    {
        if (selected is null)
        {
            return;
        }
        indicator.Jump(selected.Bounds.X);
        RestTag();
    }

    private void OnItemClick(object? sender, RoutedEventArgs arguments)
    {
        if (sender is Button { Tag: string key })
        {
            ItemChosen?.Invoke(this, key);
        }
    }

    // Only keyboard focus moves the tag (the concept's :focus-visible check); a click focuses too but the pointer already placed it.
    private void OnItemFocused(object? sender, FocusChangedEventArgs arguments)
    {
        bool keyboard = arguments.NavigationMethod is NavigationMethod.Tab or NavigationMethod.Directional;
        if (keyboard && sender is Button item)
        {
            PlaceTag(item);
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: the rail reacts to its own events wired in the constructor)
}
