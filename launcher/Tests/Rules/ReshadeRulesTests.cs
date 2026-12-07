// FILE: launcher/Tests/Rules/ReshadeRulesTests.cs
// WHAT: Tests the ReShade rules: the four states from the two files, the one rename each wish needs (none when already so, not installed or a conflict), and the refusals of an explicit switch.
// ROLE: Tests
// TALKS TO: launcher/Core/Rules/ReshadeRules.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/ReshadeState.cs

using EEH.Core.Rules;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public class ReshadeRulesTests
{
    [Fact]
    public void StatesFromTheTwoFiles()
    {
        Assert.Equal(ReshadeState.On, ReshadeRules.StateOf(true, false));
        Assert.Equal(ReshadeState.Off, ReshadeRules.StateOf(false, true));
        Assert.Equal(ReshadeState.Conflict, ReshadeRules.StateOf(true, true));
        Assert.Equal(ReshadeState.NotInstalled, ReshadeRules.StateOf(false, false));
    }

    [Fact]
    public void OneRenamePerWish()
    {
        Assert.False(ReshadeRules.SwitchTo(ReshadeState.On, false));
        Assert.True(ReshadeRules.SwitchTo(ReshadeState.Off, true));
        Assert.Null(ReshadeRules.SwitchTo(ReshadeState.On, true));
        Assert.Null(ReshadeRules.SwitchTo(ReshadeState.Off, false));
        Assert.Null(ReshadeRules.SwitchTo(ReshadeState.Conflict, true));
        Assert.Null(ReshadeRules.SwitchTo(ReshadeState.NotInstalled, false));
    }

    [Fact]
    public void RefusalsOfAnExplicitSwitch()
    {
        Assert.Null(ReshadeRules.Refusal(ReshadeState.On));
        Assert.Null(ReshadeRules.Refusal(ReshadeState.Off));
        Assert.Equal(ErrorCode.ReshadeNotInstalled, ReshadeRules.Refusal(ReshadeState.NotInstalled)!.Value.Code);
        var conflict = ReshadeRules.Refusal(ReshadeState.Conflict)!.Value;
        Assert.Equal(ErrorCode.ReshadeConflict, conflict.Code);
        Assert.Contains("d3d9.dll and d3d9.dll.eeh-disabled", conflict.Message);
    }
}
