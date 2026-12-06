// FILE: launcher/App/Design/FocusRingRadius.cs
// WHAT: Turns a button's corner radius into its focus ring's radius: the concept's ":focus-visible { outline: 2px; outline-offset: 2px }" draws the ring 4 px outside the button, so its outer corners are 4 px rounder.
// ROLE: Design
// TALKS TO: nothing
// EDIT HERE: RingOutset must stay equal to the ring's -4 margin in the BareButton theme of launcher/App/App.axaml.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using Avalonia;
using Avalonia.Data.Converters;

namespace EEH.Launcher.Design;

public sealed class FocusRingRadius : IValueConverter
{
    private const double RingOutset = 4;

    public static readonly FocusRingRadius Instance = new();

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var radius = value is CornerRadius given ? given : default;
        return new CornerRadius(
            Grow(radius.TopLeft), Grow(radius.TopRight), Grow(radius.BottomRight), Grow(radius.BottomLeft));
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException("The focus ring radius is computed one way only.");

    // A square corner stays square, as a CSS outline around a square corner does.
    private static double Grow(double corner) => corner > 0 ? corner + RingOutset : 0;

    // ===== 3. RUN: what executes when this file is used =====
    // (none: the BareButton template calls Convert through its binding)
}
