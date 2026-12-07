// FILE: launcher/Tests/Shapes/ActionResultTests.cs
// WHAT: Tests that ActionResult serializes to exactly the result lines of BUILD_PROMPT 7.1, with default serializer options, and that Guarded passes a result through and words an exception with the screen's sentence.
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

    // The screens' one exception guard (Phase 4 fix): a result passes through unchanged; an exception becomes INTERNAL with the screen's own sentence.
    [Fact]
    public void GuardedPassesAResultThroughAndWordsAnException()
    {
        ActionResult refused = ActionResult.Failure(ErrorCode.GameRunning, "plain sentence");
        Assert.Same(refused, ActionResult.Guarded(() => refused, problem => "unused " + problem));
        ActionResult stopped = ActionResult.Guarded(() => throw new InvalidOperationException("disk gone"), problem => $"The change stopped: {problem}");
        Assert.False(stopped.Ok);
        Assert.Equal((ErrorCode.Internal, "The change stopped: disk gone"), (stopped.Error!.Code, stopped.Error.Message));
    }
}
