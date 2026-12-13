// FILE: launcher/App/Design/ReorderList.cs
// WHAT: A vertical list whose rows are reordered by dragging their grip (BUILD_PROMPT 5.4, Phase 6): the pointer is captured with the grab offset kept, the row follows it 1:1 (rubber-banded past the ends on the apple-design curve), its neighbours spring aside, the list scrolls itself near the viewport's edges, and the release continues at the pointer's velocity, projected (decay 0.99) to the nearest slot (a lost capture is a release at rest); Escape cancels. Up and Down on a focused grip move its row by one with the focus kept. A released row keeps its lifted look until it lands; the list is a List and each row a ListItem for screen readers. Every motion is a launcher/App/Design/Spring.cs spring on the row's TranslateTransform, so a reduced-motion window jumps and a moving row can be grabbed again.
// ROLE: Design
// TALKS TO: launcher/App/Design/Spring.cs
// EDIT HERE: the rubber band, the edge band and speed of the auto-scroll, the velocity window and the projection's decay are the constants in SETUP; a grip is any Button with the class "grip" inside a row.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace EEH.Launcher.Design;

public sealed class ReorderList : StackPanel
{
    public const double Decay = 0.99;
    private const double RubberBand = 0.55;
    private const double EdgeBand = 40;
    private const double EdgeSpeed = 14;
    private const double SampleWindow = 100;
    private const double VelocityWindow = 80;
    private const double IdleLimit = 50;
    private const string GripClass = "grip";
    private const string DraggingClass = "dragging";

    private readonly Dictionary<Control, Spring> springs = [];
    private readonly List<(double Time, double Offset)> samples = [];
    private Control? dragged;
    private IPointer? pointer;
    private TopLevel? topLevel;
    private Point lastPointer;
    private double grabY;
    private double startOffset;
    private double offset;
    private int from;
    private int slot;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public ReorderList()
    {
        AddHandler(PointerPressedEvent, OnPressed, RoutingStrategies.Tunnel);
        AddHandler(PointerMovedEvent, OnMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerReleasedEvent, OnReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerCaptureLostEvent, (_, _) => Release(0), RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        // A screen reader meets a list of list items, as the concept's role="list" and role="listitem" (review finding 22).
        AutomationProperties.SetControlTypeOverride(this, AutomationControlType.List);
        Children.CollectionChanged += (_, change) => MarkItems(change.NewItems?.OfType<Control>() ?? []);
    }

    private static void MarkItems(IEnumerable<Control> rows)
    {
        foreach (Control row in rows)
        {
            AutomationProperties.SetAccessibilityView(row, AccessibilityView.Control);
            AutomationProperties.SetControlTypeOverride(row, AutomationControlType.ListItem);
        }
    }

    // The rubber band past an end (review finding 23, the apple-design curve): (1 - 1 / (over * 0.55 / dimension + 1)) * dimension, signed like over;
    // about 0.55:1 for a small overshoot and never farther than dimension (the list's height).
    public static double RubberBandOf(double over, double dimension) =>
        dimension <= 0 ? 0 : Math.Sign(over) * (1 - 1 / (Math.Abs(over) * RubberBand / dimension + 1)) * dimension;

    // A row moved: its old and new index, and whether the keyboard moved it. The children are already in the new order.
    public event EventHandler<(int From, int To, bool Keyboard)>? Moved;

    public bool IsDragging => dragged is not null;

    // A drag or a settling spring: the owner keeps its rows as they are until this is false.
    public bool IsBusy => dragged is not null || springs.Values.Any(spring => spring.IsMoving);

    // The slot a release at offset (the dragged row's top moved by offset) lands in: down while its bottom passes a neighbour's middle, up while its top does.
    public static int SlotFor(IReadOnlyList<double> heights, int from, double offset)
    {
        var tops = new double[heights.Count];
        for (int index = 1; index < heights.Count; index++)
        {
            tops[index] = tops[index - 1] + heights[index - 1];
        }
        double top = tops[from] + offset;
        double bottom = top + heights[from];
        int to = from;
        for (int index = from + 1; index < heights.Count && bottom > tops[index] + heights[index] / 2; index++)
        {
            to = index;
        }
        for (int index = from - 1; to <= from && index >= 0 && top < tops[index] + heights[index] / 2; index--)
        {
            to = index;
        }
        return to;
    }

    // Where the row would come to rest if it kept moving at velocity (px/s) under the decay per millisecond (the apple-design projection).
    public static double Project(double offset, double velocity, double decay = Decay) => offset + velocity / 1000 * decay / (1 - decay);

    // Least squares over the last 80 ms of (milliseconds, offset) samples; 0 when the pointer rested 50 ms or more before now.
    public static double VelocityOf(IReadOnlyList<(double Time, double Offset)> history, double now)
    {
        var recent = history.Where(sample => now - sample.Time <= VelocityWindow).ToList();
        if (recent.Count < 2 || now - recent[^1].Time >= IdleLimit)
        {
            return 0;
        }
        double meanTime = recent.Average(sample => sample.Time);
        double meanOffset = recent.Average(sample => sample.Offset);
        double spread = recent.Sum(sample => (sample.Time - meanTime) * (sample.Time - meanTime));
        double slope = spread <= 0 ? 0 : recent.Sum(sample => (sample.Time - meanTime) * (sample.Offset - meanOffset)) / spread;
        return slope * 1000;
    }

    // The row's spring on its TranslateTransform (made on first use).
    private Spring SpringOf(Control row)
    {
        if (!springs.TryGetValue(row, out Spring? spring))
        {
            var shift = row.RenderTransform as TranslateTransform ?? new TranslateTransform();
            row.RenderTransform = shift;
            spring = new Spring(row, shift.Y, value => shift.Y = value);
            springs[row] = spring;
        }
        return spring;
    }

    private List<Control> Rows => Children.ToList();

    private static double Now => Stopwatch.GetElapsedTime(0).TotalMilliseconds;

    private static Button? GripOf(object? source) =>
        (source as Visual)?.FindAncestorOfType<Button>(includeSelf: true) is Button found && found.Classes.Contains(GripClass) ? found : null;

    private Control? RowOf(Visual part) => Children.FirstOrDefault(row => row == part || row.IsVisualAncestorOf(part));

    // Press on a grip: the row lifts and follows from where it is now (a settling row is caught mid-flight).
    private void OnPressed(object? sender, PointerPressedEventArgs arguments)
    {
        if (dragged is not null || GripOf(arguments.Source) is not Button pressed || !pressed.IsEffectivelyEnabled || RowOf(pressed) is not Control row
            || !arguments.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }
        (dragged, pointer, from, slot) = (row, arguments.Pointer, Children.IndexOf(row), Children.IndexOf(row));
        startOffset = SpringOf(row).Value;
        offset = startOffset;
        grabY = arguments.GetPosition(this).Y;
        topLevel = TopLevel.GetTopLevel(this);
        lastPointer = topLevel is null ? default : arguments.GetPosition(topLevel);
        samples.Clear();
        samples.Add((Now, offset));
        row.Classes.Set(DraggingClass, true);
        arguments.Pointer.Capture(pressed);
        pressed.Focus(NavigationMethod.Pointer);
        TrapEscape(on: true);
        topLevel?.RequestAnimationFrame(_ => ScrollFrame());
        arguments.Handled = true;
    }

    private void OnMoved(object? sender, PointerEventArgs arguments)
    {
        if (dragged is null || arguments.Pointer != pointer || topLevel is null)
        {
            return;
        }
        lastPointer = arguments.GetPosition(topLevel);
        Follow();
    }

    // The row tracks the pointer 1:1 inside the list and 0.55:1 past its ends; the neighbours between its home and its slot spring aside by its height.
    private void Follow()
    {
        if (dragged is null || topLevel?.TranslatePoint(lastPointer, this) is not Point here)
        {
            return;
        }
        List<Control> rows = Rows;
        double raw = startOffset + here.Y - grabY;
        double lowest = -dragged.Bounds.Y;
        double highest = Bounds.Height - dragged.Bounds.Bottom;
        offset = raw < lowest ? lowest + RubberBandOf(raw - lowest, Bounds.Height) : raw > highest ? highest + RubberBandOf(raw - highest, Bounds.Height) : raw;
        SpringOf(dragged).Jump(offset);
        double now = Now;
        samples.Add((now, offset));
        samples.RemoveAll(sample => now - sample.Time > SampleWindow);
        slot = SlotFor(rows.Select(row => row.Bounds.Height).ToList(), from, offset);
        PartNeighbours(rows);
    }

    private void PartNeighbours(List<Control> rows)
    {
        double height = dragged!.Bounds.Height;
        for (int index = 0; index < rows.Count; index++)
        {
            if (index != from)
            {
                double aside = index > from && index <= slot ? -height : index < from && index >= slot ? height : 0;
                SpringOf(rows[index]).To(aside);
            }
        }
    }

    // Near the viewport's top or bottom edge the list scrolls (up to 14 px a frame, faster closer to the edge) and the row keeps under the pointer.
    private void ScrollFrame()
    {
        if (dragged is null || this.FindAncestorOfType<ScrollViewer>() is not ScrollViewer viewer || topLevel?.TranslatePoint(lastPointer, viewer) is not Point inside)
        {
            return;
        }
        double distance = inside.Y < EdgeBand ? inside.Y - EdgeBand : inside.Y > viewer.Viewport.Height - EdgeBand ? inside.Y - (viewer.Viewport.Height - EdgeBand) : 0;
        double step = Math.Clamp(distance / EdgeBand, -1, 1) * EdgeSpeed;
        double target = Math.Clamp(viewer.Offset.Y + step, 0, Math.Max(0, viewer.Extent.Height - viewer.Viewport.Height));
        if (Math.Abs(target - viewer.Offset.Y) > 0.01)
        {
            viewer.Offset = new Vector(viewer.Offset.X, target);
            Follow();
        }
        topLevel.RequestAnimationFrame(_ => ScrollFrame());
    }

    // Release: the velocity of the last 80 ms carries the row on; it settles in the projected slot, which is committed at once.
    private void OnReleased(object? sender, PointerReleasedEventArgs arguments)
    {
        if (dragged is null || arguments.Pointer != pointer)
        {
            return;
        }
        Release(VelocityOf(samples, Now));
        arguments.Handled = true;
    }

    // A lost capture (another window, a system gesture) counts as a release that stopped where it was (plan D.5: velocity 0).
    private void Release(double velocity)
    {
        if (dragged is null)
        {
            return;
        }
        int to = SlotFor(Rows.Select(row => row.Bounds.Height).ToList(), from, Project(offset, velocity));
        (int home, Control row) = (from, dragged);
        EndDrag();
        Place(home, to, velocity, keyboard: false);
        Land(row);
    }

    // The lifted look (surface and large shadow) stays on a released row until its spring rests, as the concept's row keeps it until it lands
    // (review finding 14); a row grabbed again on the way keeps it.
    private void Land(Control row)
    {
        if (row == dragged)
        {
            return;
        }
        if (!SpringOf(row).IsMoving || TopLevel.GetTopLevel(this) is not TopLevel top)
        {
            row.Classes.Remove(DraggingClass);
            return;
        }
        top.RequestAnimationFrame(_ => Land(row));
    }

    // Escape puts everything back where it was; nothing moves in the order.
    private void Cancel()
    {
        if (dragged is null)
        {
            return;
        }
        Control row = dragged;
        EndDrag();
        foreach (Control other in Rows.Where(other => other != row))
        {
            SpringOf(other).To(0);
        }
        SpringOf(row).To(0, null, Spring.DropResponse, Spring.DropDamping);
        Land(row);
    }

    // The drag ends; the row keeps its lifted look until Land sees its spring rest.
    private void EndDrag()
    {
        dragged = null;
        TrapEscape(on: false);
        if (pointer?.Captured is not null)
        {
            pointer.Capture(null);
        }
        pointer = null;
    }

    // FLIP: each row is moved in the children, then shifted back to where it was drawn and sprung to rest; the moved row keeps the release velocity.
    private void Place(int home, int to, double velocity, bool keyboard)
    {
        List<Control> rows = Rows;
        var drawn = rows.ToDictionary(row => row, row => row.Bounds.Y + SpringOf(row).Value);
        Control moving = rows[home];
        if (to != home)
        {
            Children.Move(home, to);
        }
        double top = 0;
        foreach (Control row in Rows)
        {
            Spring spring = SpringOf(row);
            spring.Jump(drawn[row] - top);
            spring.To(0, row == moving ? velocity : null, row == moving ? Spring.DropResponse : Spring.DefaultResponse, row == moving ? Spring.DropDamping : Spring.DefaultDamping);
            top += row.Bounds.Height;
        }
        if (to != home)
        {
            Moved?.Invoke(this, (home, to, keyboard));
        }
    }

    // Up and Down on a focused grip move its row by one (nothing at the ends); the grip keeps the focus.
    private void OnKeyDown(object? sender, KeyEventArgs arguments)
    {
        if (arguments.Key is not (Key.Up or Key.Down) || dragged is not null || GripOf(arguments.Source) is not Button focused || RowOf(focused) is not Control row)
        {
            return;
        }
        arguments.Handled = true;
        int home = Children.IndexOf(row);
        int to = home + (arguments.Key == Key.Down ? 1 : -1);
        if (to < 0 || to >= Children.Count)
        {
            return;
        }
        Place(home, to, 0, keyboard: true);
        focused.Focus(NavigationMethod.Directional);
    }

    // Escape goes to the focused control, not the captured pointer: while dragging it is caught on the window first, so the stage never closes the panel.
    private void TrapEscape(bool on)
    {
        topLevel?.RemoveHandler(KeyDownEvent, OnEscape);
        if (on)
        {
            topLevel?.AddHandler(KeyDownEvent, OnEscape, RoutingStrategies.Tunnel);
        }
    }

    private void OnEscape(object? sender, KeyEventArgs arguments)
    {
        if (arguments.Key == Key.Escape && dragged is not null)
        {
            arguments.Handled = true;
            Cancel();
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: the Mods screen's installed section, launcher/App/Screens/ModsInstalledSection.axaml.cs, fills the rows and listens to Moved)
}
