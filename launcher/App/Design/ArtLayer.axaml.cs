// FILE: launcher/App/Design/ArtLayer.axaml.cs
// WHAT: The stage's game art: decodes the data-folder art bytes into pictures, shows them full bleed (or the gradient fallback), hands the sprites to the buttons and paints, for the glass, what lies behind it (blurred art as the layer shows it, plus the shades).
// ROLE: Design
// TALKS TO: launcher/App/Design/ArtLayer.axaml, launcher/App/Design/CoverImage.cs, launcher/Core/Shapes/ArtAssets.cs
// EDIT HERE: decoding is in Decode; what the glass sees is PaintBackdrop; the layer order is in launcher/App/Design/ArtLayer.axaml.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using EEH.Core.Shapes;

namespace EEH.Launcher.Design;

public partial class ArtLayer : UserControl
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public ArtLayer()
    {
        InitializeComponent();
        Blurred.PropertyChanged += (_, change) =>
        {
            if (change.Property == OpacityProperty)
            {
                PictureChanged?.Invoke(this, EventArgs.Empty);
            }
        };
    }

    // Raised when what the glass sees changes: new pictures, a new size, or the blurred layer's crossfade.
    public event EventHandler? PictureChanged;

    public Bitmap? KeyArtBlur { get; private set; }

    public Bitmap? PlayButton { get; private set; }

    public Bitmap? CloseButton { get; private set; }

    public Bitmap? HeroWarrior { get; private set; }

    // The three profile portraits in the concept's HEROES order (warrior, knight, ranger); a missing one is null (the screens draw the plain disc).
    public IReadOnlyList<Bitmap?> HeroPortraits { get; private set; } = [null, null, null];

    public bool HasArt => Sharp.Picture is not null;

    // The blurred copy; the stage springs its Opacity when a panel opens.
    public Control BlurredLayer => Blurred;

    // Decodes in memory (no file access here: the bytes come from launcher/Core/Actions/AppearanceActions.cs). Returns one sentence per picture that failed.
    public IReadOnlyList<string> Load(ArtAssets art)
    {
        var problems = new List<string>();
        Sharp.Picture = Decode(art.KeyArt, "key art", problems);
        KeyArtBlur = Decode(art.KeyArtBlur, "blurred key art", problems);
        Blurred.Picture = KeyArtBlur;
        PlayButton = Decode(art.PlayButton, "play button", problems);
        CloseButton = Decode(art.CloseButton, "close button", problems);
        HeroWarrior = Decode(art.HeroWarrior, "warrior portrait", problems);
        HeroPortraits = [HeroWarrior, Decode(art.HeroKnight, "knight portrait", problems), Decode(art.HeroRanger, "ranger portrait", problems)];
        Fallback.IsVisible = !HasArt;
        PictureChanged?.Invoke(this, EventArgs.Empty);
        return problems;
    }

    // What the concept's backdrop-filter would blur, in this layer's coordinates: the pre-blurred art standing in for the blurred sharp art,
    // the scale(1.04) blurred layer over it by its crossfade opacity (exact at both ends), then the three shades. Nothing without art (plain tint glass).
    public void PaintBackdrop(DrawingContext context)
    {
        var picture = KeyArtBlur;
        if (picture is null)
        {
            return;
        }
        var source = new Rect(picture.Size);
        var cover = CoverImage.CoverRect(Bounds.Size, picture.Size);
        context.DrawImage(picture, source, cover);
        using (context.PushTransform(BlurredTransform()))
        using (context.PushOpacity(Blurred.Opacity))
        {
            context.DrawImage(picture, source, cover);
        }
        foreach (var shade in new[] { ShadeTop, ShadeBottom, ShadeCorner })
        {
            context.DrawRectangle(shade.Background, null, shade.Bounds);
        }
    }

    // The blurred layer's RenderTransform about its RenderTransformOrigin, as Avalonia applies it.
    private Matrix BlurredTransform()
    {
        var transform = Blurred.RenderTransform?.Value ?? Matrix.Identity;
        var origin = Blurred.RenderTransformOrigin.ToPixels(Blurred.Bounds.Size);
        return Matrix.CreateTranslation(-origin.X, -origin.Y) * transform * Matrix.CreateTranslation(origin.X, origin.Y);
    }

    private static Bitmap? Decode(byte[]? bytes, string label, List<string> problems)
    {
        if (bytes is null)
        {
            return null;
        }
        try
        {
            using var stream = new MemoryStream(bytes);
            return new Bitmap(stream);
        }
        catch (Exception problem)
        {
            problems.Add($"ArtLayer.Decode: the {label} could not be decoded: {problem.Message}");
            return null;
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // A size change moves the cover rectangle, so the glass sampling it must redraw.
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == BoundsProperty)
        {
            PictureChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
