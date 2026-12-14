// FILE: launcher/App/Design/SegmentedControl.cs
// WHAT: A segmented control with equal-width segments and one thumb that springs to the chosen segment (the concept's .seg; the glass variant is the platform switch). Each segment is a toggle button checked only while chosen, so UI Automation reports which one is selected (the concept's aria-pressed); the control is a named Group for UI Automation.
// ROLE: Design
// TALKS TO: launcher/App/Design/IconGlyph.cs, launcher/App/Design/Spring.cs
// EDIT HERE: colours, sizes and the glass variant are styles in launcher/App/App.axaml (classes segment, segment-thumb, on-glass).

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace EEH.Launcher.Design;

public sealed class SegmentedControl : Border
{
    private const string SegmentClass = "segment";
    private const string ThumbClass = "segment-thumb";
    private const string SelectedClass = "selected";
    private const string OnGlassClass = "on-glass";
    private const double IconSize = 15;
    private const double IconGap = 6;

    public static readonly StyledProperty<bool> OnGlassProperty =
        AvaloniaProperty.Register<SegmentedControl, bool>(nameof(OnGlass));

    private readonly UniformGrid row = new() { Rows = 1 };
    private readonly Border thumb = new() { HorizontalAlignment = HorizontalAlignment.Left, IsHitTestVisible = false };
    private readonly TranslateTransform slide = new();
    private readonly List<Segment> segments = new();
    private readonly Spring spring;
    private int index;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public SegmentedControl()
    {
        thumb.Classes.Add(ThumbClass);
        thumb.RenderTransform = slide;
        Child = new Panel { Children = { thumb, row } };
        spring = new Spring(thumb, 0, left => slide.X = left);
        row.SizeChanged += (_, _) => PlaceThumb();
    }

    public event EventHandler<string>? SelectionChanged;

    public bool OnGlass
    {
        get => GetValue(OnGlassProperty);
        set => SetValue(OnGlassProperty, value);
    }

    public string SelectedKey => segments.Count == 0 ? string.Empty : (string)segments[index].Tag!;

    // label may be null for an icon-only segment; automationName defaults to the label.
    public void AddSegment(string key, string? label, Geometry? icon, string? automationName = null)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = IconGap, VerticalAlignment = VerticalAlignment.Center };
        if (icon is not null)
        {
            content.Children.Add(new IconGlyph { Data = icon, Width = IconSize, Height = IconSize, VerticalAlignment = VerticalAlignment.Center });
        }
        if (label is not null)
        {
            content.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
        }
        var button = new Segment(() => Choose(key)) { Tag = key, Content = content, IsChecked = segments.Count == 0 };
        button.Classes.Add(SegmentClass);
        button.Classes.Set(SelectedClass, segments.Count == 0);
        AutomationProperties.SetName(button, automationName ?? label ?? key);
        button.KeyDown += OnSegmentKeyDown;
        segments.Add(button);
        row.Children.Add(button);
    }

    private void OnSegmentKeyDown(object? sender, KeyEventArgs args)
    {
        if (sender is not Segment focused || args.KeyModifiers != KeyModifiers.None)
        {
            return;
        }
        var available = segments.Where(segment => segment.IsEffectivelyEnabled).ToList();
        int current = available.IndexOf(focused);
        if (current < 0)
        {
            return;
        }
        int next = args.Key switch
        {
            Key.Left => (current + available.Count - 1) % available.Count,
            Key.Right => (current + 1) % available.Count,
            Key.Home => 0,
            Key.End => available.Count - 1,
            _ => -1,
        };
        if (next >= 0)
        {
            Segment target = available[next];
            Choose((string)target.Tag!);
            target.Focus(NavigationMethod.Directional);
            args.Handled = true;
        }
    }

    public void Choose(string key)
    {
        int chosen = segments.FindIndex(segment => segment.Tag as string == key);
        if (chosen < 0)
        {
            return;
        }
        index = chosen;
        for (int each = 0; each < segments.Count; each++)
        {
            segments[each].Classes.Set(SelectedClass, each == index);
            segments[each].IsChecked = each == index;
        }
        spring.To(index * SegmentWidth());
        SelectionChanged?.Invoke(this, key);
    }

    // Turns one segment off (it cannot be chosen; help says why to a screen reader) or on again.
    public void SetSegmentEnabled(string key, bool enabled, string? help)
    {
        Segment? found = segments.Find(segment => segment.Tag as string == key);
        if (found is not null)
        {
            found.IsEnabled = enabled;
            AutomationProperties.SetHelpText(found, enabled ? null : help);
        }
    }

    public bool IsSegmentEnabled(string key) => segments.Find(segment => segment.Tag as string == key)?.IsEnabled == true;

    private double SegmentWidth() => segments.Count == 0 ? 0 : row.Bounds.Width / segments.Count;

    private void PlaceThumb()
    {
        thumb.Width = SegmentWidth();
        spring.Jump(index * SegmentWidth());
    }

    // The control itself is a named Group in UI Automation's control view (a Border's own peer is not a control element), so a screen reader announces the
    // group's name (AutomationProperties.Name, for example "Mode") before its segments.
    protected override AutomationPeer OnCreateAutomationPeer() => new GroupPeer(this);

    private sealed class GroupPeer(SegmentedControl owner) : ControlAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

        protected override bool IsControlElementCore() => true;

        protected override bool IsContentElementCore() => true;
    }

    // A segment: styled as a Button (the Button.segment styles in App.axaml), but a toggle button for UI Automation. A click or the automation
    // Toggle chooses it; it never unchecks itself, because one segment is always chosen.
    private sealed class Segment(Action choose) : ToggleButton
    {
        protected override Type StyleKeyOverride => typeof(Button);

        protected override void Toggle() => choose();
    }

    // ===== 3. RUN: what executes when this file is used =====
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == OnGlassProperty)
        {
            Classes.Set(OnGlassClass, OnGlass);
        }
    }
}
