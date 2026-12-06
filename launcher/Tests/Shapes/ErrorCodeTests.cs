// FILE: launcher/Tests/Shapes/ErrorCodeTests.cs
// WHAT: Tests that every ErrorCode serializes to its UPPER_SNAKE_CASE wire name and reads back (BUILD_PROMPT 7.1).
// ROLE: Tests
// TALKS TO: launcher/Core/Shapes/ErrorCode.cs

using System.Text.Json;
using System.Text.RegularExpressions;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public class ErrorCodeTests
{
    [Theory]
    [InlineData(ErrorCode.GameRunning, "GAME_RUNNING")]
    [InlineData(ErrorCode.NotFound, "NOT_FOUND")]
    [InlineData(ErrorCode.InvalidArgument, "INVALID_ARGUMENT")]
    [InlineData(ErrorCode.UnknownCommand, "UNKNOWN_COMMAND")]
    [InlineData(ErrorCode.Internal, "INTERNAL")]
    public void EachCodeWritesAndReadsItsWireName(ErrorCode code, string wireName)
    {
        string json = JsonSerializer.Serialize(code);

        Assert.Equal($"\"{wireName}\"", json);
        Assert.Equal(code, JsonSerializer.Deserialize<ErrorCode>(json));
    }

    [Fact]
    public void EveryMemberHasAnUpperSnakeCaseWireName()
    {
        foreach (ErrorCode code in Enum.GetValues<ErrorCode>())
        {
            string wireName = JsonSerializer.Deserialize<string>(JsonSerializer.Serialize(code))!;

            Assert.Matches(new Regex("^[A-Z]+(_[A-Z]+)*$"), wireName);
        }
    }
}
