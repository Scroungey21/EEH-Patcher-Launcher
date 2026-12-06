// FILE: launcher/App/Design/NameTag.cs
// WHAT: The one glass name tag under the nav rail: shows an item's name, springs sideways to sit centred under it, fades in and out (the concept's placeTag).
// ROLE: Design
// TALKS TO: launcher/App/Design/GlassSurface.cs, launcher/App/Design/Spring.cs
// EDIT HERE: the lift and appear threshold are in SETUP; where it goes is decided by launcher/App/Design/NavRail.axaml.cs.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace EEH.Launcher.Design;

public sealed class NameTag : GlassSurface
{
    private const double LiftWhenHidden = -4;
    private const double AppearThreshold = 0.05;
    private const string TextKey = "GlassTextBrush";

    private readonly TextBlock label;
    private readonly TranslateTransform shift = new();
    private readonly Spring horizontal;
    private readonly Spring visibility;
    private double shown;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public NameTag()
    {
        IsStrong = true;
        IsHitTestVisible = false;
        Opacity = 0;
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        Padding = new Thickness(12, 5);
        AutomationProperties.SetAccessibilityView(this, AccessibilityView.Raw);
        label = new TextBlock { FontWeight = FontWeight.SemiBold, FontSize = 13, LetterSpacing = 0.065 };
        label.Bind(TextBlock.ForegroundProperty, label.GetResourceObservable(TextKey));
        Child = label;
        RenderTransform = shift;
        horizontal = new Spring(this, 0, MoveTo);
        visibility = new Spring(this, 0, FadeTo);
    }

    public string Text => label.Text ?? string.Empty;

    public double Left => horizontal.Target;

    public double ShownWidth => DesiredSize.Width;

    // centre and minimumLeft are in the rail's coordinates; the tag may overhang the rail's left edge by up to -minimumLeft.
    public void ShowAt(string text, double centre, double minimumLeft)
    {
        label.Text = text;
        // The label's change does not invalidate this tag's own measure yet, so without this the width would be the previous name's.
        InvalidateMeasure();
        Measure(Size.Infinity);
        double left = Math.Max(minimumLeft, centre - DesiredSize.Width / 2);
        if (shown < AppearThreshold)
        {
            horizontal.Jump(left);
        }
        horizontal.To(left);
        visibility.To(1);
    }

    public void Hide()
    {
        visibility.To(0);
    }

    private void MoveTo(double left)
    {
        shift.X = left;
        InvalidateVisual();
    }

    private void FadeTo(double opacity)
    {
        shown = opacity;
        Opacity = opacity;
        shift.Y = (1 - opacity) * LiftWhenHidden;
        InvalidateVisual();
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: the nav rail calls ShowAt and Hide)
}
