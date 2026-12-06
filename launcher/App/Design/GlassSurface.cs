// FILE: launcher/App/Design/GlassSurface.cs
// WHAT: The glass material: has the art layer paint what lies behind this element (pre-blurred key art and shades, at this element's offset, so it reads as see-through blur), then draws the glass tint, the top edge light and the rim, clipped to its corner radius.
// ROLE: Design
// TALKS TO: launcher/App/Design/ArtLayer.axaml, launcher/App/Design/ArtLayer.axaml.cs
// EDIT HERE: the token keys are in SETUP; the drawing order mirrors the concept's .glass rule (shadow, blur, tint, inset edge, inset rim). No live blur (BUILD_PROMPT 4.1); what the sample contains is ArtLayer.PaintBackdrop.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace EEH.Launcher.Design;

public class GlassSurface : Decorator
{
    private const string TintKey = "GlassBrush";
    private const string StrongTintKey = "GlassStrongBrush";
    private const string EdgeKey = "GlassEdgeBrush";
    private const string RimKey = "GlassRimBrush";
    private const string ShadowsKey = "GlassShadows";

    // Set once on the window; every glass element below it samples this art layer.
    public static readonly AttachedProperty<ArtLayer?> BackdropProperty =
        AvaloniaProperty.RegisterAttached<GlassSurface, Visual, ArtLayer?>("Backdrop", inherits: true);

    public static readonly StyledProperty<double> RadiusProperty =
        AvaloniaProperty.Register<GlassSurface, double>(nameof(Radius), double.PositiveInfinity);

    public static readonly StyledProperty<bool> IsStrongProperty =
        AvaloniaProperty.Register<GlassSurface, bool>(nameof(IsStrong));

    public static readonly StyledProperty<IBrush?> TintProperty =
        AvaloniaProperty.Register<GlassSurface, IBrush?>(nameof(Tint));

    public static readonly StyledProperty<IBrush?> EdgeProperty =
        AvaloniaProperty.Register<GlassSurface, IBrush?>(nameof(Edge));

    public static readonly StyledProperty<IBrush?> RimProperty =
        AvaloniaProperty.Register<GlassSurface, IBrush?>(nameof(Rim));

    public static readonly StyledProperty<BoxShadows> ShadowsProperty =
        AvaloniaProperty.Register<GlassSurface, BoxShadows>(nameof(Shadows));

    private ArtLayer? watched;
    private IDisposable? tintBinding;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    static GlassSurface()
    {
        AffectsRender<GlassSurface>(RadiusProperty, TintProperty, EdgeProperty, RimProperty, ShadowsProperty, BackdropProperty);
    }

    public GlassSurface()
    {
        ClipToBounds = false;
        tintBinding = Bind(TintProperty, this.GetResourceObservable(TintKey));
        Bind(EdgeProperty, this.GetResourceObservable(EdgeKey));
        Bind(RimProperty, this.GetResourceObservable(RimKey));
        Bind(ShadowsProperty, this.GetResourceObservable(ShadowsKey));
    }

    public static ArtLayer? GetBackdrop(Visual visual) => visual.GetValue(BackdropProperty);

    public static void SetBackdrop(Visual visual, ArtLayer? value) => visual.SetValue(BackdropProperty, value);

    // Infinity means a capsule: half the shorter side.
    public double Radius
    {
        get => GetValue(RadiusProperty);
        set => SetValue(RadiusProperty, value);
    }

    // The concept's .glass-strong: the denser tint for the name tag and cards.
    public bool IsStrong
    {
        get => GetValue(IsStrongProperty);
        set => SetValue(IsStrongProperty, value);
    }

    public IBrush? Tint
    {
        get => GetValue(TintProperty);
        set => SetValue(TintProperty, value);
    }

    public IBrush? Edge
    {
        get => GetValue(EdgeProperty);
        set => SetValue(EdgeProperty, value);
    }

    public IBrush? Rim
    {
        get => GetValue(RimProperty);
        set => SetValue(RimProperty, value);
    }

    public BoxShadows Shadows
    {
        get => GetValue(ShadowsProperty);
        set => SetValue(ShadowsProperty, value);
    }

    private RoundedRect Shape()
    {
        var size = Bounds.Size;
        double radius = Math.Min(Radius, Math.Min(size.Width, size.Height) / 2);
        return new RoundedRect(new Rect(size), radius);
    }

    // What lies behind, as the art layer paints it for glass (blurred art plus shades), placed where the art layer has it, seen from this element: that is what makes the glass look see-through.
    private void DrawBackdrop(DrawingContext context)
    {
        var backdrop = GetBackdrop(this);
        var toHere = backdrop?.TransformToVisual(this);
        if (backdrop is null || toHere is null)
        {
            return;
        }
        using (context.PushTransform(toHere.Value))
        {
            backdrop.PaintBackdrop(context);
        }
    }

    // The concept's "inset 0 1px 0 var(--glass-edge)": a one-pixel light along the top curve.
    private void DrawEdge(DrawingContext context, RoundedRect shape)
    {
        if (Edge is null)
        {
            return;
        }
        double radius = shape.RadiiTopLeft.X;
        var outer = new RectangleGeometry(shape.Rect, radius, radius);
        var lowered = new RectangleGeometry(shape.Rect.Translate(new Vector(0, 1)), radius, radius);
        context.DrawGeometry(Edge, null, new CombinedGeometry(GeometryCombineMode.Exclude, outer, lowered));
    }

    private void WatchBackdrop(ArtLayer? backdrop)
    {
        if (watched is not null)
        {
            watched.PictureChanged -= OnBackdropChanged;
        }
        watched = backdrop;
        if (watched is not null)
        {
            watched.PictureChanged += OnBackdropChanged;
        }
    }

    private void OnBackdropChanged(object? sender, EventArgs arguments) => InvalidateVisual();

    // ===== 3. RUN: what executes when this file is used =====
    public override void Render(DrawingContext context)
    {
        if (Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            return;
        }
        var shape = Shape();
        context.DrawRectangle(null, null, shape, Shadows);
        using (context.PushClip(shape))
        {
            DrawBackdrop(context);
            context.DrawRectangle(Tint, null, shape.Rect);
            DrawEdge(context, shape);
        }
        if (Rim is not null)
        {
            context.DrawRectangle(null, new Pen(Rim, 1), shape.Deflate(0.5, 0.5));
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == BackdropProperty)
        {
            WatchBackdrop(GetBackdrop(this));
        }
        else if (change.Property == IsStrongProperty)
        {
            tintBinding?.Dispose();
            tintBinding = Bind(TintProperty, this.GetResourceObservable(IsStrong ? StrongTintKey : TintKey));
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs arguments)
    {
        base.OnAttachedToVisualTree(arguments);
        WatchBackdrop(GetBackdrop(this));
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs arguments)
    {
        base.OnDetachedFromVisualTree(arguments);
        WatchBackdrop(null);
    }
}
