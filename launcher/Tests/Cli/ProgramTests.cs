// FILE: launcher/Tests/Cli/ProgramTests.cs
// WHAT: Tests the eeh-core entrance through Program.Run: the exact JSON line printed and the exit code for each kind of command line (the removed Phase 4 apk-record included).
// ROLE: Tests
// TALKS TO: launcher/Cli/Program.cs, launcher/Cli/JsonLineProgress.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Tests/Actions/GameFolderFixture.cs

using System.Text.Json;
using EEH.Cli;
using EEH.Core.Shapes;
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

    // The Phase 4 stub was removed in Phase 9a (build stage B): apk-record is now an unknown command, and nothing is written.
    [Fact]
    public void TheRemovedApkRecordIsAnUnknownCommand()
    {
        var (exitCode, output) = Invoke("apk-record", "{\"file\":\"C:\\\\eeh-no-such\\\\x.apk\"}");

        Assert.Equal(1, exitCode);
        Assert.Equal("UNKNOWN_COMMAND", ErrorCodeOf(output));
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

    [Theory]
    [InlineData("[1,2]")]
    [InlineData("\"C:\\\\Games\"")]
    [InlineData("42")]
    public void JsonArgumentsThatAreNotAnObjectPrintInvalidArgumentAndExitOne(string json)
    {
        var (exitCode, output) = Invoke("version", "--json-args", json);

        Assert.Equal(1, exitCode);
        Assert.Equal("INVALID_ARGUMENT", ErrorCodeOf(output));
    }

    [Fact]
    public void ProgressIsWrittenAsOneJsonLinePerReport()
    {
        var writer = new StringWriter();
        var progress = new JsonLineProgress(writer);

        progress.Report(new ProgressLine("hashing", 12, 156));

        Assert.Equal("{\"type\":\"progress\",\"step\":\"hashing\",\"done\":12,\"total\":156}\n", writer.ToString());
    }

    [Fact]
    public void AnEmptyObjectIsAcceptedByVersion()
    {
        var (exitCode, _) = Invoke("version", "--json-args", "{}");

        Assert.Equal(0, exitCode);
    }

    // An unknown key is refused instead of silently auto-detecting another install: a typo like "pathh" never reaches the action. version takes none.
    [Theory]
    [InlineData("version", "{\"path\":\"C:\\\\Games\"}")]
    [InlineData("detect", "{\"pathh\":\"C:\\\\nowhere\"}")]
    [InlineData("check-files", "{\"path\":\"C:\\\\nowhere\",\"extra\":1}")]
    [InlineData("patch-state", "{\"Pathh\":\"C:\\\\nowhere\"}")]
    [InlineData("extract-art", "{\"artfolder\":\"C:\\\\nowhere\"}")]
    public void AnUnknownKeyIsInvalidArgument(string command, string json)
    {
        var (exitCode, output) = Invoke(command, "--json-args", json);

        Assert.Equal(1, exitCode);
        Assert.Equal("INVALID_ARGUMENT", ErrorCodeOf(output));
    }

    private static string PathArguments(string folder) => JsonSerializer.Serialize(new Dictionary<string, string> { ["path"] = folder });

    [Theory]
    [InlineData("detect")]
    [InlineData("check-files")]
    [InlineData("patch-state")]
    [InlineData("extract-art")]
    public void APathOfTheWrongTypeIsInvalidArgument(string command)
    {
        var (exitCode, output) = Invoke(command, "--json-args", "{\"path\":5}");

        Assert.Equal(1, exitCode);
        Assert.Equal("INVALID_ARGUMENT", ErrorCodeOf(output));
    }

    [Fact]
    public void DetectOnAFolderWithoutTheGamePrintsInstallNotFound()
    {
        string missing = Path.Combine(Path.GetTempPath(), $"eeh-missing-{Guid.NewGuid():N}");

        var (exitCode, output) = Invoke("detect", "--json-args", PathArguments(missing));

        Assert.Equal(1, exitCode);
        Assert.Equal("INSTALL_NOT_FOUND", ErrorCodeOf(output));
    }

    [Fact]
    public void ExtractArtOnAFolderWithoutTheGamePrintsInstallNotFound()
    {
        string missing = Path.Combine(Path.GetTempPath(), $"eeh-missing-{Guid.NewGuid():N}");

        var (exitCode, output) = Invoke("extract-art", "--json-args", PathArguments(missing));

        Assert.Equal(1, exitCode);
        Assert.Equal("INSTALL_NOT_FOUND", ErrorCodeOf(output));
    }

    [Fact]
    public void DetectPrintsTheInstallRecord()
    {
        using var game = new GameFolderFixture();

        var (exitCode, output) = Invoke("detect", "--json-args", PathArguments(game.Folder));

        Assert.Equal(0, exitCode);
        string expected = JsonSerializer.Serialize(new { folder = game.Folder, source = "argument", engineVersion = "4.6.3f1", executableBits = 32, restorationFolder = game.Restoration });
        Assert.Equal($"{{\"type\":\"result\",\"ok\":true,\"data\":{{\"install\":{expected}}}}}\n", output);
    }

    [Fact]
    public void CheckFilesStreamsProgressLinesThenOneResultLine()
    {
        using var game = new GameFolderFixture();

        var (exitCode, output) = Invoke("check-files", "--json-args", PathArguments(game.Folder));

        Assert.Equal(0, exitCode);
        string[] lines = output.TrimEnd('\n').Split('\n');
        int total = GameFolderFixture.BaselinePaths.Length;
        Assert.Equal(total + 2, lines.Length);
        Assert.All(lines[..^1], line => Assert.StartsWith("{\"type\":\"progress\",\"step\":\"hashing\",", line));
        Assert.Equal($"{{\"type\":\"progress\",\"step\":\"hashing\",\"done\":{total},\"total\":{total}}}", lines[^2]);
        using JsonDocument result = JsonDocument.Parse(lines[^1]);
        Assert.Equal("result", result.RootElement.GetProperty("type").GetString());
        Assert.Equal(total, result.RootElement.GetProperty("data").GetProperty("files").GetProperty("checked").GetInt32());
    }

    [Fact]
    public void PatchStatePrintsTheStateByItsWireName()
    {
        using var game = new GameFolderFixture();
        game.WriteGameFile(GameFolderFixture.LivePath, GameFolderFixture.OriginalBuild);

        var (exitCode, output) = Invoke("patch-state", "--json-args", PathArguments(game.Folder));

        Assert.Equal(0, exitCode);
        using JsonDocument result = JsonDocument.Parse(output);
        Assert.Equal("original", result.RootElement.GetProperty("data").GetProperty("patch").GetProperty("state").GetString());
    }
}
