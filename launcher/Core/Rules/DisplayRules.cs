// FILE: launcher/Core/Rules/DisplayRules.cs
// WHAT: Pure decisions of the Display options (BUILD_PROMPT 5.5, launch arguments): which width and height graphics-set accepts, which sizes the Display select offers (the monitor's modes of at least 1280 x 720, else the concept's three, always with the profile's own size), and a profile display changed by graphics-set.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/DisplayResolution.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/ProfileDisplay.cs
// EDIT HERE: the limits and the fallback sizes are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class DisplayRules
{
    private const int MinimumWidth = 640;
    private const int MaximumWidth = 7680;
    private const int MinimumHeight = 480;
    private const int MaximumHeight = 4320;
    private const int OfferedWidth = 1280;
    private const int OfferedHeight = 720;
    private const string BothMessage = "Give the width and the height together (or neither). Nothing was changed.";
    private const string RangeMessage = "The display size {0} x {1} is outside {2}..{3} by {4}..{5}. Nothing was changed.";
    private static readonly IReadOnlyList<DisplayResolution> FallbackSizes = [new(1280, 720), new(1920, 1080), new(2560, 1440)];

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // DISPLAY_INVALID when only one of width and height is given or either lies outside the limits; null when both are fine or neither is given.
    public static (ErrorCode Code, string Message)? Refusal(int? width, int? height)
    {
        if (width is null && height is null)
        {
            return null;
        }
        if (width is null || height is null)
        {
            return (ErrorCode.DisplayInvalid, BothMessage);
        }
        bool inside = width >= MinimumWidth && width <= MaximumWidth && height >= MinimumHeight && height <= MaximumHeight;
        return inside ? null : (ErrorCode.DisplayInvalid, string.Format(RangeMessage, width, height, MinimumWidth, MaximumWidth, MinimumHeight, MaximumHeight));
    }

    // The sizes of the Display select: the monitor's distinct modes of at least 1280 x 720 (the concept's three when there are none), plus current,
    // sorted by width then height.
    public static IReadOnlyList<DisplayResolution> Offered(IReadOnlyList<DisplayResolution> monitorModes, DisplayResolution current)
    {
        IEnumerable<DisplayResolution> large = monitorModes.Where(mode => mode.Width >= OfferedWidth && mode.Height >= OfferedHeight);
        IReadOnlyList<DisplayResolution> chosen = large.Any() ? large.ToList() : FallbackSizes;
        return chosen.Append(current).Distinct().OrderBy(mode => mode.Width).ThenBy(mode => mode.Height).ToList();
    }

    // The profile's display with the given parts changed (null keeps a part).
    public static ProfileDisplay Changed(ProfileDisplay current, int? width, int? height, bool? windowed)
    {
        return new ProfileDisplay(width ?? current.Width, height ?? current.Height, windowed ?? current.Windowed);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/LaunchOptionsActions.cs and launcher/Tests/Rules/DisplayRulesTests.cs)
}
