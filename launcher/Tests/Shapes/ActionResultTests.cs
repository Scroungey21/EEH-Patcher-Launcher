// FILE: launcher/Tests/Shapes/ActionResultTests.cs
// WHAT: Tests that ActionResult serializes to exactly the result lines of BUILD_PROMPT 7.1, with default serializer options.
// ROLE: Tests
// TALKS TO: launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs

using System.Text.Json;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public class ActionResultTests
{
    [Fact]
    public void SuccessWritesTypeOkAndDataWithoutError()
    {
        var data = new Dictionary<string, object?> { ["version"] = "0.1.0", ["count"] = 3, ["missing"] = null };

        string json = JsonSerializer.Serialize(ActionResult.Success(data));

        Assert.Equal("{\"type\":\"result\",\"ok\":true,\"data\":{\"version\":\"0.1.0\",\"count\":3,\"missing\":null}}", json);
    }

    [Fact]
    public void FailureWritesTypeOkAndErrorWithoutData()
    {
        string json = JsonSerializer.Serialize(ActionResult.Failure(ErrorCode.GameRunning, "plain sentence"));

        Assert.Equal("{\"type\":\"result\",\"ok\":false,\"error\":{\"code\":\"GAME_RUNNING\",\"message\":\"plain sentence\"}}", json);
    }
}
