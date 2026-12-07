// FILE: launcher/App/Design/SwitchControl.cs
// WHAT: The concept's on/off switch (.switch): a 42 x 25 pill on the strong fill whose teal stone fill fades in when on, with a white knob that springs 17 px to the right. A toggle button, so UI Automation reports and changes its state (the concept's role="switch" and aria-checked); disabled at half opacity.
// ROLE: Design
// TALKS TO: launcher/App/Design/Spring.cs
// EDIT HERE: the sizes are the concept's CSS numbers in SETUP; the colours are the tokens FillStrongBrush, TealStoneBrush, KnobBrush and KnobShadow of Design/Tokens.axaml; the template and focus ring are the BareButton theme of App.axaml (class "switch"), the track and the disabled opacity are in Design/PanelStyles.axaml.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;

namespace EEH.Launcher.Design;

public sealed class SwitchControl : ToggleButton
{
    private const string SwitchClass = "switch";
    private const double TrackWidth = 42;
    private const double TrackHeight = 25;
    private const double KnobSize = 21;
    private const double KnobInset = 2;
    private const double KnobTravel = 17;

    private readonly Border fill = new() { CornerRadius = new CornerRadius(TrackHeight / 2), Opacity = 0, IsHitTestVisible = false };
    private readonly Border knob = new()
    {
        Width = KnobSize, Height = KnobSize, CornerRadius = new CornerRadius(KnobSize / 2), Margin = new Thickness(KnobInset),
        HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false,
    };
    private readonly TranslateTransform slide = new();
    private readonly Spring motion;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public SwitchControl()
    {
        Classes.Add(SwitchClass);
        Width = TrackWidth;
        Height = TrackHeight;
        CornerRadius = new CornerRadius(TrackHeight / 2);
        knob.RenderTransform = slide;
        fill.Bind(Border.BackgroundProperty, this.GetResourceObservable("TealStoneBrush"));
        knob.Bind(Border.BackgroundProperty, this.GetResourceObservable("KnobBrush"));
        knob.Bind(Border.BoxShadowProperty, this.GetResourceObservable("KnobShadow"));
        Content = new Panel { Width = TrackWidth, Height = TrackHeight, Children = { fill, knob } };
        motion = new Spring(this, 0, Apply);
    }

    // The fill's opacity and the knob's travel follow one spring from 0 (off) to 1 (on).
    private void Apply(double progress)
    {
        fill.Opacity = progress;
        slide.X = progress * KnobTravel;
    }

    // ===== 3. RUN: what executes when this file is used =====
    // Styled as a Button (the BareButton theme: no Fluent plates, the keyboard focus ring), but a toggle button for UI Automation.
    protected override Type StyleKeyOverride => typeof(Button);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsCheckedProperty)
        {
            motion.To(IsChecked == true ? 1 : 0);
        }
    }

    // A switch shown for the first time takes its state without moving.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs arguments)
    {
        base.OnAttachedToVisualTree(arguments);
        motion.Jump(IsChecked == true ? 1 : 0);
    }
}
