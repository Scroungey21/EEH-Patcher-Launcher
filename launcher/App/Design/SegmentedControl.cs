// FILE: launcher/App/Design/SegmentedControl.cs
// WHAT: A segmented control with equal-width segments and one thumb that springs to the chosen segment (the concept's .seg; the glass variant is the platform switch).
// ROLE: Design
// TALKS TO: launcher/App/Design/IconGlyph.cs, launcher/App/Design/Spring.cs
// EDIT HERE: colours, sizes and the glass variant are styles in launcher/App/App.axaml (classes segment, segment-thumb, on-glass).

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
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
    private readonly List<Button> segments = new();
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
        var button = new Button { Tag = key, Content = content };
        button.Classes.Add(SegmentClass);
        button.Classes.Set(SelectedClass, segments.Count == 0);
        AutomationProperties.SetName(button, automationName ?? label ?? key);
        button.Click += (_, _) => Choose(key);
        segments.Add(button);
        row.Children.Add(button);
    }

    public void Choose(string key)
    {
        int chosen = segments.FindIndex(segment => segment.Tag as string == key);
        if (chosen < 0)
        {
            return;
        }
        segments[index].Classes.Remove(SelectedClass);
        index = chosen;
        segments[index].Classes.Add(SelectedClass);
        spring.To(index * SegmentWidth());
        SelectionChanged?.Invoke(this, key);
    }

    private double SegmentWidth() => segments.Count == 0 ? 0 : row.Bounds.Width / segments.Count;

    private void PlaceThumb()
    {
        thumb.Width = SegmentWidth();
        spring.Jump(index * SegmentWidth());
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
