// FILE: launcher/Tests/Rules/DisplayRulesTests.cs
// WHAT: Tests the display rules: both or neither of width and height, the limits, the sizes offered (the monitor's large modes made distinct and sorted, the concept's three when none, the profile's own size always), and a display changed part by part.
// ROLE: Tests
// TALKS TO: launcher/Core/Rules/DisplayRules.cs, launcher/Core/Shapes/DisplayResolution.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/ProfileDisplay.cs

using EEH.Core.Rules;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public class DisplayRulesTests
{
    [Fact]
    public void WidthAndHeightTogetherInsideTheLimits()
    {
        Assert.Null(DisplayRules.Refusal(null, null));
        Assert.Null(DisplayRules.Refusal(1920, 1080));
        Assert.Null(DisplayRules.Refusal(640, 480));
        Assert.Null(DisplayRules.Refusal(7680, 4320));
        Assert.Equal(ErrorCode.DisplayInvalid, DisplayRules.Refusal(1920, null)!.Value.Code);
        Assert.Equal(ErrorCode.DisplayInvalid, DisplayRules.Refusal(null, 1080)!.Value.Code);
        Assert.Equal(ErrorCode.DisplayInvalid, DisplayRules.Refusal(100, 100)!.Value.Code);
        Assert.Equal(ErrorCode.DisplayInvalid, DisplayRules.Refusal(7681, 1080)!.Value.Code);
        Assert.Equal(ErrorCode.DisplayInvalid, DisplayRules.Refusal(1920, 4321)!.Value.Code);
    }

    [Fact]
    public void OfferedSizes()
    {
        IReadOnlyList<DisplayResolution> monitor = [new(1920, 1080), new(800, 600), new(1280, 720), new(1920, 1080), new(1280, 1024)];
        Assert.Equal([new(1280, 720), new(1280, 1024), new(1920, 1080)], DisplayRules.Offered(monitor, new DisplayResolution(1920, 1080)));
        Assert.Equal([new(1280, 720), new(1600, 900), new(1920, 1080), new(2560, 1440)], DisplayRules.Offered([], new DisplayResolution(1600, 900)));
        Assert.Equal([new(1280, 720), new(1920, 1080), new(2560, 1440)], DisplayRules.Offered([new(800, 600)], new DisplayResolution(1920, 1080)));
    }

    [Fact]
    public void ChangedPartByPart()
    {
        var current = new ProfileDisplay(1920, 1080, false);
        Assert.Equal(current, DisplayRules.Changed(current, null, null, null));
        Assert.Equal(new ProfileDisplay(1280, 720, false), DisplayRules.Changed(current, 1280, 720, null));
        Assert.Equal(new ProfileDisplay(1920, 1080, true), DisplayRules.Changed(current, null, null, true));
    }
}
