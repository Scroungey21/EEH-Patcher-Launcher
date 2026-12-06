// FILE: launcher/App/Design/Sheet.axaml.cs
// WHAT: The confirmation sheet's behaviour (the concept's confirmSheet and setSheet): AskAsync shows a title, a body and a teal (primary) or rust (destructive) confirm button, springs in (opacity and scale 0.96 to 1; a jump under reduced motion), focuses the confirm button (Cancel for a destructive question), exposes the card to UI Automation as a window named by the title, keeps Tab inside the card, and answers true only for the confirm button; Escape, Cancel and the scrim answer false. Focus goes back to the control that had it.
// ROLE: Design
// TALKS TO: launcher/App/Design/Sheet.axaml, launcher/App/Design/Spring.cs
// EDIT HERE: one sheet lives in the stage (launcher/App/MainWindow.axaml) and every screen asks through it; the stage places it over the open panel with SetArea.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;

namespace EEH.Launcher.Design;

public partial class Sheet : UserControl
{
    private const double CardWidth = 440;
    private const double WidthShare = 0.92;
    private const double StartScale = 0.96;
    private const double HiddenBelow = 0.01;
    private const string PrimaryClass = "btn-primary";
    private const string DestructiveClass = "btn-destructive";

    private readonly Spring motion;
    private readonly ScaleTransform cardScale;
    private TaskCompletionSource<bool>? answer;
    private IInputElement? opener;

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
        Scrim.PointerPressed += OnScrimPressed;
        Area.SizeChanged += (_, _) => Card.Width = Math.Min(CardWidth, Area.Bounds.Width * WidthShare);
        AddHandler(KeyDownEvent, OnSheetKeyDown, RoutingStrategies.Tunnel);
    }

    // True from AskAsync until the answer; the stage checks it so Escape never closes the panel behind an open sheet.
    public bool IsOpen => answer is not null;

    // The title, body and confirm word shown now (for the headless tests and UI Automation).
    public string Title => TitleText.Text ?? string.Empty;

    public string Body => BodyText.Text ?? string.Empty;

    public Button Confirm => ConfirmButton;

    public Button Cancel => CancelButton;

    // The concept's "over an open panel, centred on it": the stage hands in the panel's margins; Thickness 0 centres it on the window.
    public void SetArea(Thickness area) => Area.Margin = area;

    // Shows the sheet and waits for the answer. A second call while one is open answers false at once (one question at a time).
    public Task<bool> AskAsync(string title, string body, string confirmLabel, bool destructive)
    {
        if (answer is not null)
        {
            return Task.FromResult(false);
        }
        TitleText.Text = title;
        BodyText.Text = body;
        ConfirmButton.Content = confirmLabel;
        ConfirmButton.Classes.Set(PrimaryClass, !destructive);
        ConfirmButton.Classes.Set(DestructiveClass, destructive);
        AutomationProperties.SetName(Card, title);
        AutomationProperties.SetHelpText(Card, body);
        opener = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        answer = new TaskCompletionSource<bool>();
        IsVisible = true;
        IsHitTestVisible = true;
        motion.To(1);
        Button first = destructive ? CancelButton : ConfirmButton;
        Dispatcher.UIThread.Post(() => FocusFirst(first), DispatcherPriority.Loaded);
        return answer.Task;
    }

    // After the layout pass: a sheet hidden since start-up has no template yet, so its buttons join the visual tree (and can take focus) only once it is
    // laid out. A destructive question starts on Cancel, so Enter or Space pressed by habit never removes or rolls back anything.
    private void FocusFirst(Button first)
    {
        if (IsOpen)
        {
            first.Focus(NavigationMethod.Tab);
        }
    }

    // Answers false, as Escape does; the stage calls it when Escape reaches the window while the sheet is open.
    public void Dismiss() => Close(false);

    private void Close(bool result)
    {
        TaskCompletionSource<bool>? pending = answer;
        if (pending is null)
        {
            return;
        }
        answer = null;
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

    private void OnScrimPressed(object? sender, PointerPressedEventArgs arguments)
    {
        Close(false);
        arguments.Handled = true;
    }

    // Escape answers false; Tab and Shift+Tab stay on the card's two buttons (the card's TabNavigation is Cycle; this also catches focus that left it).
    private void OnSheetKeyDown(object? sender, KeyEventArgs arguments)
    {
        if (!IsOpen)
        {
            return;
        }
        if (arguments.Key == Key.Escape)
        {
            Close(false);
            arguments.Handled = true;
        }
        else if (arguments.Key == Key.Tab)
        {
            bool onConfirm = ReferenceEquals(TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement(), ConfirmButton);
            (onConfirm ? CancelButton : ConfirmButton).Focus(NavigationMethod.Tab);
            arguments.Handled = true;
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: the stage, launcher/App/MainWindow.axaml.cs, hosts the one sheet and screens call AskAsync)
}
