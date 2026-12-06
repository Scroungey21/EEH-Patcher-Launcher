// FILE: launcher/App/Design/CoverImage.cs
// WHAT: Draws one picture so it covers the whole control, anchored like the concept's "background-size: cover; background-position: 50% 38%".
// ROLE: Design
// TALKS TO: nothing
// EDIT HERE: the anchor is HorizontalAnchor and VerticalAnchor in SETUP; launcher/App/Design/ArtLayer.axaml.cs (PaintBackdrop, drawn by the glass) uses the same CoverRect so the glass sample lines up.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace EEH.Launcher.Design;

public sealed class CoverImage : Control
{
    private const double HorizontalAnchor = 0.5;
    private const double VerticalAnchor = 0.38;

    public static readonly StyledProperty<Bitmap?> PictureProperty =
        AvaloniaProperty.Register<CoverImage, Bitmap?>(nameof(Picture));

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    static CoverImage()
    {
        AffectsRender<CoverImage>(PictureProperty);
    }

    public Bitmap? Picture
    {
        get => GetValue(PictureProperty);
        set => SetValue(PictureProperty, value);
    }

    // Where a picture of pictureSize lands when it covers an area of areaSize (CSS percentage positioning: offset = (area - picture) * anchor).
    public static Rect CoverRect(Size areaSize, Size pictureSize)
    {
        if (pictureSize.Width <= 0 || pictureSize.Height <= 0)
        {
            return new Rect(areaSize);
        }
        double scale = Math.Max(areaSize.Width / pictureSize.Width, areaSize.Height / pictureSize.Height);
        double width = pictureSize.Width * scale;
        double height = pictureSize.Height * scale;
        return new Rect((areaSize.Width - width) * HorizontalAnchor, (areaSize.Height - height) * VerticalAnchor, width, height);
    }

    // ===== 3. RUN: what executes when this file is used =====
    public override void Render(DrawingContext context)
    {
        if (Picture is null)
        {
            return;
        }
        using (context.PushClip(new Rect(Bounds.Size)))
        {
            context.DrawImage(Picture, new Rect(Picture.Size), CoverRect(Bounds.Size, Picture.Size));
        }
    }
}
