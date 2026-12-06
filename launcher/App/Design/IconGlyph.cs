// FILE: launcher/App/Design/IconGlyph.cs
// WHAT: Draws one icon geometry from launcher/App/Design/Icons.axaml (24-unit view box) scaled to its size, stroked or filled in the inherited text colour, like an SVG with currentColor.
// ROLE: Design
// TALKS TO: nothing
// EDIT HERE: line joins and caps are round for every icon (the concept mixes round and flat caps; the difference is under a pixel at 19 px).

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace EEH.Launcher.Design;

public sealed class IconGlyph : Control
{
    private const double ViewBox = 24;

    public static readonly StyledProperty<Geometry?> DataProperty =
        AvaloniaProperty.Register<IconGlyph, Geometry?>(nameof(Data));

    public static readonly StyledProperty<double> StrokeThicknessProperty =
        AvaloniaProperty.Register<IconGlyph, double>(nameof(StrokeThickness), 1.7);

    public static readonly StyledProperty<bool> IsFilledProperty =
        AvaloniaProperty.Register<IconGlyph, bool>(nameof(IsFilled));

    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        TextElement.ForegroundProperty.AddOwner<IconGlyph>();

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    static IconGlyph()
    {
        AffectsRender<IconGlyph>(DataProperty, StrokeThicknessProperty, IsFilledProperty, ForegroundProperty);
    }

    public Geometry? Data
    {
        get => GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    public double StrokeThickness
    {
        get => GetValue(StrokeThicknessProperty);
        set => SetValue(StrokeThicknessProperty, value);
    }

    public bool IsFilled
    {
        get => GetValue(IsFilledProperty);
        set => SetValue(IsFilledProperty, value);
    }

    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    // ===== 3. RUN: what executes when this file is used =====
    public override void Render(DrawingContext context)
    {
        if (Data is null || Foreground is null || Bounds.Width <= 0)
        {
            return;
        }
        double scale = Math.Min(Bounds.Width, Bounds.Height) / ViewBox;
        var pen = IsFilled ? null : new Pen(Foreground, StrokeThickness, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        using (context.PushTransform(Matrix.CreateScale(scale, scale)))
        {
            context.DrawGeometry(IsFilled ? Foreground : null, pen, Data);
        }
    }
}
