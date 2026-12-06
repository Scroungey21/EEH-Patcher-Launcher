// FILE: launcher/Tests/Cli/PatchCommandsTests.cs
// WHAT: Tests the Phase 2 commands through Program.Run on fake installs: verify and repair refusals (they would run the real patcher, so only the refusals run here), remove-patch, list-backups and rollback end to end with their progress lines and result line, unknown keys, and BACKUP_NOT_FOUND.
// ROLE: Tests
// TALKS TO: launcher/Cli/Program.cs, launcher/Tests/Actions/FakePatcher.cs, launcher/Tests/Actions/GameFolderFixture.cs, launcher/Tests/Actions/PatchLifecycleCollection.cs

using System.Text.Json;
using EEH.Cli;
using Xunit;

namespace EEH.Tests;

[Collection(PatchLifecycleCollection.Name)]
public class PatchCommandsTests
{
    private static (int ExitCode, string[] Lines) Invoke(string command, object arguments)
    {
        var writer = new StringWriter();
        int exitCode = Program.Run([command, "--json-args", JsonSerializer.Serialize(arguments)], writer);
        return (exitCode, writer.ToString().TrimEnd('\n').Split('\n'));
    }

    private static JsonElement ResultOf(string[] lines)
    {
        using JsonDocument result = JsonDocument.Parse(lines[^1]);
        Assert.Equal("result", result.RootElement.GetProperty("type").GetString());
        return result.RootElement.Clone();
    }

    private static string ErrorCodeOf(string[] lines) => ResultOf(lines).GetProperty("error").GetProperty("code").GetString()!;

    [Theory]
    [InlineData("verify")]
    [InlineData("repair")]
    [InlineData("remove-patch")]
    public void WithoutAnOriginalTheCommandsRefuse(string command)
    {
        (GameFolderFixture game, _) = FakePatcher.NewGame();
        using GameFolderFixture cleanup = game;
        File.Delete(game.GamePath(GameFolderFixture.OriginalPath));
        IReadOnlyDictionary<string, string> before = game.Snapshot();

        var (exitCode, lines) = Invoke(command, new { path = game.Folder });

        Assert.Equal(1, exitCode);
        Assert.Single(lines);
        Assert.Equal("ORIGINAL_MISSING", ErrorCodeOf(lines));
        Assert.Equal(before, game.Snapshot());
    }

    [Theory]
    [InlineData("verify", "{\"path\":\"C:\\\\nowhere\",\"output\":\"C:\\\\x\"}")]
    [InlineData("repair", "{\"path\":\"C:\\\\nowhere\",\"outputFolder\":\"C:\\\\x\"}")]
    [InlineData("remove-patch", "{\"path\":\"C:\\\\nowhere\",\"backup\":\"x\"}")]
    [InlineData("rollback", "{\"path\":\"C:\\\\nowhere\",\"id\":\"x\"}")]
    [InlineData("list-backups", "{\"folder\":\"C:\\\\nowhere\"}")]
    public void AnUnknownKeyIsInvalidArgument(string command, string json)
    {
        var writer = new StringWriter();

        int exitCode = Program.Run([command, "--json-args", json], writer);

        Assert.Equal(1, exitCode);
        Assert.Equal("INVALID_ARGUMENT", ErrorCodeOf(writer.ToString().TrimEnd('\n').Split('\n')));
    }

    [Fact]
    public void VerifyRefusesAnOutputFolderInsideTheGame()
    {
        (GameFolderFixture game, _) = FakePatcher.NewGame();
        using GameFolderFixture cleanup = game;

        var (exitCode, lines) = Invoke("verify", new { path = game.Folder, outputFolder = game.GamePath("epic_Data/Managed/out") });

        Assert.Equal(1, exitCode);
        Assert.Equal("INVALID_ARGUMENT", ErrorCodeOf(lines));
        Assert.False(Directory.Exists(game.GamePath("epic_Data/Managed/out")));
    }

    [Fact]
    public void RemovePatchListBackupsAndRollbackRunEndToEnd()
    {
        (GameFolderFixture game, byte[] original) = FakePatcher.NewGame();
        using GameFolderFixture cleanup = game;
        IReadOnlyDictionary<string, string> before = game.Snapshot();

        var (removeExit, removeLines) = Invoke("remove-patch", new { path = game.Folder });

        Assert.Equal(0, removeExit);
        Assert.Equal("{\"type\":\"progress\",\"step\":\"backing-up\",\"done\":0,\"total\":2}", removeLines[0]);
        JsonElement removed = ResultOf(removeLines).GetProperty("data");
        Assert.Equal("original", removed.GetProperty("patch").GetProperty("state").GetString());
        Assert.Equal("remove_patch", removed.GetProperty("operation").GetProperty("operation").GetString());
        Assert.True(removed.GetProperty("operation").GetProperty("changed").GetBoolean());
        string id = removed.GetProperty("operation").GetProperty("backup").GetProperty("id").GetString()!;

        var (listExit, listLines) = Invoke("list-backups", new { path = game.Folder });

        Assert.Equal(0, listExit);
        JsonElement listed = ResultOf(listLines).GetProperty("data").GetProperty("backups");
        Assert.Equal(1, listed.GetArrayLength());
        Assert.Equal(id, listed[0].GetProperty("id").GetString());
        Assert.Equal("launcher", listed[0].GetProperty("kind").GetString());

        var (missingExit, missingLines) = Invoke("rollback", new { path = game.Folder, backup = "20000101_000000" });

        Assert.Equal(1, missingExit);
        Assert.Equal("BACKUP_NOT_FOUND", ErrorCodeOf(missingLines));

        var (rollbackExit, rollbackLines) = Invoke("rollback", new { path = game.Folder, backup = id });

        Assert.Equal(0, rollbackExit);
        Assert.Equal("{\"type\":\"progress\",\"step\":\"checking-backup\",\"done\":0,\"total\":2}", rollbackLines[0]);
        Assert.Equal(id, ResultOf(rollbackLines).GetProperty("data").GetProperty("operation").GetProperty("rolledBackTo").GetString());
        Assert.Equal(before, game.Snapshot());
        Assert.Equal(GameFolderFixture.Hash(original), game.HashOfGameFile(GameFolderFixture.OriginalPath));
    }
}
