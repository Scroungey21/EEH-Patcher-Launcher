// FILE: launcher/Tests/Cli/ProgramTests.cs
// WHAT: Tests the eeh-core entrance through Program.Run: the exact JSON line printed and the exit code for each kind of command line.
// ROLE: Tests
// TALKS TO: launcher/Cli/Program.cs

using System.Text.Json;
using EEH.Cli;
using Xunit;

namespace EEH.Tests;

public class ProgramTests
{
    private static (int ExitCode, string Output) Invoke(params string[] arguments)
    {
        var writer = new StringWriter();
        int exitCode = Program.Run(arguments, writer);
        return (exitCode, writer.ToString());
    }

    private static string ErrorCodeOf(string output)
    {
        using JsonDocument line = JsonDocument.Parse(output);
        return line.RootElement.GetProperty("error").GetProperty("code").GetString()!;
    }

    [Theory]
    [InlineData("--version")]
    [InlineData("version")]
    public void VersionPrintsOneOkResultLineAndExitsZero(string argument)
    {
        var (exitCode, output) = Invoke(argument);

        Assert.Equal(0, exitCode);
        Assert.Matches(@"^\{""type"":""result"",""ok"":true,""data"":\{""version"":""\d+\.\d+\.\d+""\}\}\n$", output);
    }

    [Fact]
    public void UnknownCommandPrintsUnknownCommandAndExitsOne()
    {
        var (exitCode, output) = Invoke("frobnicate");

        Assert.Equal(1, exitCode);
        Assert.Equal("{\"type\":\"result\",\"ok\":false,\"error\":{\"code\":\"UNKNOWN_COMMAND\",\"message\":\"Unknown command: frobnicate\"}}\n", output);
    }

    [Fact]
    public void NoCommandPrintsInvalidArgumentAndExitsOne()
    {
        var (exitCode, output) = Invoke();

        Assert.Equal(1, exitCode);
        Assert.Equal("INVALID_ARGUMENT", ErrorCodeOf(output));
    }

    [Theory]
    [InlineData("version", "extra")]
    [InlineData("version", "--json-args")]
    [InlineData("version", "--json-args", "{not json")]
    public void BadExtraArgumentsPrintInvalidArgumentAndExitOne(params string[] arguments)
    {
        var (exitCode, output) = Invoke(arguments);

        Assert.Equal(1, exitCode);
        Assert.Equal("INVALID_ARGUMENT", ErrorCodeOf(output));
    }

    [Fact]
    public void ValidJsonArgumentsAreAccepted()
    {
        var (exitCode, _) = Invoke("version", "--json-args", "{\"path\":\"C:\\\\Games\"}");

        Assert.Equal(0, exitCode);
    }
}
