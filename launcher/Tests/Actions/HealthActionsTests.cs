// FILE: launcher/Tests/Actions/HealthActionsTests.cs
// WHAT: Tests that the Health action group reports the core version as an ok result.
// ROLE: Tests
// TALKS TO: launcher/Core/Actions/HealthActions.cs

using EEH.Core.Actions;
using Xunit;

namespace EEH.Tests;

public class HealthActionsTests
{
    [Fact]
    public void GetVersionReturnsOkWithASemanticVersion()
    {
        var result = HealthActions.GetVersion();

        Assert.True(result.Ok);
        Assert.Null(result.Error);
        Assert.Matches(@"^\d+\.\d+\.\d+", (string)result.Data!["version"]!);
    }
}
