// FILE: launcher/App/Design/Sheet.axaml.cs
// WHAT: The confirmation sheet's behaviour (the concept's confirmSheet and setSheet): AskAsync shows a title, a body and a teal (primary) or rust (destructive) confirm button, springs in (opacity and scale 0.96 to 1; a jump under reduced motion), focuses the confirm button (Cancel for a destructive question), exposes the card to UI Automation as a window named by the title, keeps Tab inside the card, and answers true only for the confirm button; Escape, Cancel and the scrim answer false. AskNameAsync adds a one-line name field (Rename, Duplicate): it starts focused with its text selected, and the confirm button and Enter answer only while the trimmed text is not empty. PresentAsync (Phase 9a, the Android import) shows a section's own content in a scrolling slot and hands every answer to that section, which changes the sheet's words and buttons (Change) and ends it (Finish); the scrim does nothing then. Focus goes back to the control that had it.
// ROLE: Design
// TALKS TO: launcher/App/Design/Sheet.axaml, launcher/App/Design/Spring.cs, launcher/App/Design/SwitchControl.cs
// EDIT HERE: one sheet lives in the stage (launcher/App/MainWindow.axaml) and every screen asks through it; the stage places it over the open panel with SetArea. The name's own rules (length, uniqueness) stay in the core: the field only refuses an empty name. The presented content is the section's: the sheet only hosts it, keeps Tab inside it and passes the answers on.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace EEH.Launcher.Design;

public partial class Sheet : UserControl
{
    private const double CardWidth = 440;
    private const double WidthShare = 0.92;
    private const double HeightMargin = 16;
    private const double StartScale = 0.96;
    private const double HiddenBelow = 0.01;
    private const string PrimaryClass = "btn-primary";
    private const string DestructiveClass = "btn-destructive";
    private const string CancelWord = "Cancel";

    private readonly Spring motion;
    private readonly ScaleTransform cardScale;
    private TaskCompletionSource<bool>? answer;
    private IInputElement? opener;
    private Action<bool>? presenter;
    private bool asksName;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public Sheet()
    {
        InitializeComponent();
        cardScale = (ScaleTransform)Card.RenderTransform!;
        AutomationProperties.SetControlTypeOverride(Card, AutomationControlType.Window);
        AutomationProperties.SetIsControlElementOverride(Card, true);
        motion = new Spring(Card, 0, Apply);
        CancelButton.Click += (_, _) => Close(false);
        ConfirmButton.Click += (_, _) => Close(true);
        NameBox.TextChanged += (_, _) => ConfirmButton.IsEnabled = !asksName || HasName;
        Scrim.PointerPressed += OnScrimPressed;
        Area.SizeChanged += (_, _) => FitCard();
        AddHandler(KeyDownEvent, OnSheetKeyDown, RoutingStrategies.Tunnel);
    }

    // True from AskAsync, AskNameAsync or PresentAsync until the sheet closes; the stage checks it so Escape never closes the panel behind an open sheet.
    public bool IsOpen => answer is not null;

    // True while a section's content is presented (PresentAsync until Finish).
    public bool IsPresenting => presenter is not null;

    // The title, body and confirm word shown now (for the headless tests and UI Automation).
    public string Title => TitleText.Text ?? string.Empty;

    public string Body => BodyText.Text ?? string.Empty;

    public Button Confirm => ConfirmButton;

    public Button Cancel => CancelButton;

    // The name field of AskNameAsync (hidden for a plain question).
    public TextBox NameField => NameBox;

    private bool HasName => !string.IsNullOrWhiteSpace(NameBox.Text);

    // The concept's "over an open panel, centred on it": the stage hands in the panel's margins; Thickness 0 centres it on the window.
    public void SetArea(Thickness area) => Area.Margin = area;

    // Width min(440, 92 % of the area); height at most the area less 16 px above and below, so a tall content slot scrolls instead of leaving the window.
    private void FitCard()
    {
        Card.Width = Math.Min(CardWidth, Area.Bounds.Width * WidthShare);
        Card.MaxHeight = Math.Max(0, Area.Bounds.Height - 2 * HeightMargin);
    }

    // Shows the sheet and waits for the answer. A second call while one is open answers false at once (one question at a time).
    public Task<bool> AskAsync(string title, string body, string confirmLabel, bool destructive)
    {
        if (answer is not null)
        {
            return Task.FromResult(false);
        }
        ShowPlain(asking: false);
        return Open(title, body, confirmLabel, destructive, destructive ? CancelButton : ConfirmButton);
    }

    // The same sheet with a one-line name field named fieldName for UI Automation: the trimmed text when confirmed, null otherwise (also when a question
    // is already open). maximumLength is the core's limit, so the field cannot take more.
    public async Task<string?> AskNameAsync(string title, string body, string confirmLabel, string fieldName, string initial, int maximumLength)
    {
        if (answer is not null)
        {
            return null;
        }
        ShowPlain(asking: true);
        NameBox.MaxLength = maximumLength;
        NameBox.Text = initial;
        AutomationProperties.SetName(NameBox, fieldName);
        ConfirmButton.IsEnabled = HasName;
        bool confirmed = await Open(title, body, confirmLabel, false, NameBox);
        return confirmed ? NameBox.Text?.Trim() : null;
    }

    // A plain question: no slot, the body shown, Cancel named Cancel and shown, the confirm button on (a name question turns it off while empty).
    private void ShowPlain(bool asking)
    {
        asksName = asking;
        NameRow.IsVisible = asking;
        SlotScroll.IsVisible = false;
        Slot.Content = null;
        BodyText.IsVisible = true;
        CancelButton.Content = CancelWord;
        CancelButton.IsVisible = true;
        ConfirmButton.IsEnabled = true;
    }

    // Presents a section's content under the title and body (the Android import). Confirm, Cancel, Escape and Dismiss do not close the sheet: each answer
    // (true for the confirm button, false otherwise) goes to answered, and the section changes the sheet (Change, SetConfirmEnabled) or ends it (Finish).
    // The task ends at Finish; false at once when a question is already open. first takes the focus (the content's first stop).
    public Task<bool> PresentAsync(string title, string body, Control content, string confirmLabel, Control first, Action<bool> answered)
    {
        if (answer is not null)
        {
            return Task.FromResult(false);
        }
        ShowPlain(asking: false);
        presenter = answered;
        Slot.Content = content;
        SlotScroll.IsVisible = true;
        SlotScroll.Offset = default;
        return Open(title, body, confirmLabel, false, first);
    }

    // A question with one switch under the body (Phase 6: Remove patch's "Also revert all mods first"): the answer and the switch, which starts as optionOn.
    // Built on PresentAsync, so it answers (false, false) at once when a question is already open; a destructive one starts on Cancel.
    public async Task<(bool Confirmed, bool Option)> AskWithOptionAsync(string title, string body, string confirmLabel, bool destructive, string optionLabel, bool optionOn)
    {
        var option = new SwitchControl { Margin = new Thickness(12, 0, 0, 0), IsChecked = optionOn };
        AutomationProperties.SetName(option, optionLabel);
        DockPanel.SetDock(option, Dock.Right);
        var line = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
        line.Children.AddRange([option, new TextBlock { Text = optionLabel, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap }]);
        bool confirmed = false;
        Task<bool> presented = PresentAsync(title, body, line, confirmLabel, destructive ? CancelButton : option, yes =>
        {
            confirmed = yes;
            Finish();
        });
        Change(title, body, confirmLabel, destructive, CancelWord, null);
        await presented;
        return (confirmed, confirmed && option.IsChecked == true);
    }

    // The presented sheet's next state: its words, a teal or rust confirm button, the Cancel button's word (null hides it), and the control that takes the
    // focus now (null keeps it where it is). The confirm button keeps its on or off state (SetConfirmEnabled).
    public void Change(string title, string body, string confirmLabel, bool destructive, string? cancelLabel, Control? focus)
    {
        if (presenter is null)
        {
            return;
        }
        ShowWords(title, body, confirmLabel, destructive);
        CancelButton.Content = cancelLabel ?? CancelWord;
        CancelButton.IsVisible = cancelLabel is not null;
        if (focus is not null)
        {
            Dispatcher.UIThread.Post(() => FocusFirst(focus), DispatcherPriority.Loaded);
        }
    }

    // The presented sheet's confirm button on or off (Import waits for complete inputs). Turning it off while it has the focus first hands the focus to
    // Cancel (or the first stop), so the focus never drops out of the card to the window behind it.
    public void SetConfirmEnabled(bool on)
    {
        if (!on && ConfirmButton.IsFocused && TabStops().FirstOrDefault(stop => !ReferenceEquals(stop, ConfirmButton)) is Control other)
        {
            other.Focus(NavigationMethod.Tab);
        }
        ConfirmButton.IsEnabled = on;
    }

    // Ends a presented sheet: it springs out and focus goes back to the control that opened it.
    public void Finish()
    {
        if (presenter is null)
        {
            return;
        }
        presenter = null;
        End(true);
    }

    private Task<bool> Open(string title, string body, string confirmLabel, bool destructive, Control first)
    {
        ShowWords(title, body, confirmLabel, destructive);
        opener = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        answer = new TaskCompletionSource<bool>();
        TrapKeys(TopLevel.GetTopLevel(this), on: true);
        IsVisible = true;
        IsHitTestVisible = true;
        motion.To(1);
        Dispatcher.UIThread.Post(() => FocusFirst(first), DispatcherPriority.Loaded);
        return answer.Task;
    }

    private void ShowWords(string title, string body, string confirmLabel, bool destructive)
    {
        TitleText.Text = title;
        BodyText.Text = body;
        BodyText.IsVisible = body.Length > 0;
        ConfirmButton.Content = confirmLabel;
        ConfirmButton.Classes.Set(PrimaryClass, !destructive);
        ConfirmButton.Classes.Set(DestructiveClass, destructive);
        AutomationProperties.SetName(Card, title);
        AutomationProperties.SetHelpText(Card, body);
    }

    // After the layout pass: a sheet hidden since start-up has no template yet, so its buttons join the visual tree (and can take focus) only once it is
    // laid out. A destructive question starts on Cancel, so Enter or Space pressed by habit never removes or rolls back anything; a name question starts
    // in its field with the text selected.
    private void FocusFirst(Control first)
    {
        if (!IsOpen)
        {
            return;
        }
        first.Focus(NavigationMethod.Tab);
        if (first is TextBox field && asksName)
        {
            field.SelectAll();
        }
    }

    // Answers false, as Escape does; the stage calls it when Escape reaches the window while the sheet is open.
    public void Dismiss() => Close(false);

    // A presented sheet hands the answer to its section; a question closes with it.
    private void Close(bool result)
    {
        if (presenter is { } answered)
        {
            answered(result);
            return;
        }
        if (answer is null || (result && asksName && !HasName))
        {
            return;
        }
        End(result);
    }

    private void End(bool result)
    {
        TaskCompletionSource<bool>? pending = answer;
        if (pending is null)
        {
            return;
        }
        answer = null;
        TrapKeys(TopLevel.GetTopLevel(this), on: false);
        IsHitTestVisible = false;
        motion.To(0);
        if (opener is InputElement { IsEffectivelyEnabled: true, IsEffectivelyVisible: true } back)
        {
            back.Focus(NavigationMethod.Tab);
        }
        opener = null;
        pending.TrySetResult(result);
    }

    // The concept's setSheet: opacity p, scale 0.96 + 0.04 p; the scrim fades with it; hidden once closed.
    private void Apply(double progress)
    {
        Card.Opacity = progress;
        Scrim.Opacity = progress;
        cardScale.ScaleX = StartScale + progress * (1 - StartScale);
        cardScale.ScaleY = cardScale.ScaleX;
        IsVisible = progress >= HiddenBelow || IsOpen;
    }

    // A plain question answers false; a presented sheet ignores the press, so a stray click never drops typed paths or stops an import.
    private void OnScrimPressed(object? sender, PointerPressedEventArgs arguments)
    {
        if (presenter is null)
        {
            Close(false);
        }
        arguments.Handled = true;
    }

    // Escape answers false; Enter in the name field answers true when a name is there, and Enter in a field of the presented content answers true while
    // the confirm button is on (the Android import's path field); Tab and Shift+Tab stay on the card's stops (the content's
    // controls, the field, Cancel, and the confirm button while it is on; the card's TabNavigation is Cycle, this also catches focus that left it).
    private void OnSheetKeyDown(object? sender, KeyEventArgs arguments)
    {
        if (!IsOpen)
        {
            return;
        }
        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        if (arguments.Key == Key.Escape)
        {
            Close(false);
            arguments.Handled = true;
        }
        else if (arguments.Key == Key.Enter && asksName && ReferenceEquals(focused, NameBox))
        {
            Close(true);
            arguments.Handled = true;
        }
        else if (arguments.Key == Key.Enter && presenter is not null && focused is TextBox field && Slot.IsVisualAncestorOf(field) && ConfirmButton.IsEnabled)
        {
            Close(true);
            arguments.Handled = true;
        }
        else if (arguments.Key == Key.Tab)
        {
            MoveFocus(focused, arguments.KeyModifiers.HasFlag(KeyModifiers.Shift));
            arguments.Handled = true;
        }
    }

    // While the sheet is open its keys are also caught at the window (tunnel), so Tab, Escape and Enter still reach the card when the focus has fallen
    // to the window itself (a focused control that was hidden or turned off); the sheet's own handler stays for a sheet without a window.
    private void TrapKeys(TopLevel? top, bool on)
    {
        if (top is null)
        {
            return;
        }
        top.RemoveHandler(KeyDownEvent, OnSheetKeyDown);
        if (on)
        {
            top.AddHandler(KeyDownEvent, OnSheetKeyDown, RoutingStrategies.Tunnel);
        }
    }

    private void MoveFocus(IInputElement? focused, bool backwards)
    {
        List<Control> stops = TabStops();
        int at = focused is Control control ? stops.IndexOf(control) : -1;
        int next = at < 0 ? stops.Count - 1 : (at + (backwards ? stops.Count - 1 : 1)) % stops.Count;
        stops[next].Focus(NavigationMethod.Tab);
    }

    // The slot's own stops in visual order (focusable, a tab stop, shown and on), then the name field, Cancel while shown and the confirm button while on.
    private List<Control> TabStops()
    {
        var stops = new List<Control>();
        if (SlotScroll.IsVisible)
        {
            stops.AddRange(Slot.GetVisualDescendants().OfType<InputElement>()
                .Where(stop => stop.Focusable && KeyboardNavigation.GetIsTabStop(stop) && stop.IsEffectivelyVisible && stop.IsEffectivelyEnabled)
                .OfType<Control>());
        }
        if (asksName)
        {
            stops.Add(NameBox);
        }
        if (CancelButton.IsVisible)
        {
            stops.Add(CancelButton);
        }
        if (ConfirmButton.IsEnabled)
        {
            stops.Add(ConfirmButton);
        }
        return stops;
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: the stage, launcher/App/MainWindow.axaml.cs, hosts the one sheet; screens call AskAsync and AskNameAsync, and Home's Android cluster PresentAsync)
}
