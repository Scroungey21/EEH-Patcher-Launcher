// FILE: launcher/Tests/Cli/PlayCommandsTests.cs
// WHAT: Tests play, launch-options, graphics-set and the Phase 5 commands (gameplay-set, flag-file, flags-write) through Program.Run on the run's default scratch save: unknown keys are refused, flag-file prints a preset's exact content, the standard input listener cancels play only on the force-quit line (not on android-import's cancel line), a play on a patched_verified fake install prints progress, then session starting, running and exited, then the result with the summary, and a force-quit line on the input ends the held fake (skipped while any other epic.exe runs, since the CLI uses the real game check).
// ROLE: Tests
// TALKS TO: launcher/Cli/Program.cs, launcher/Cli/StandardInputListener.cs, launcher/Core/Connections/GameProcessConnection.cs, launcher/Core/Connections/SessionConnection.cs, launcher/Tests/Actions/FakeGameFixture.cs, launcher/Tests/Actions/GameFolderFixture.cs, launcher/Tests/Actions/SavesCollection.cs, launcher/Tests/Actions/ScratchSaveFixture.cs, launcher/Tests/BlockingReader.cs, launcher/Core/Connections/IlPatcherConnection.cs

using System.Text.Json;
using EEH.Cli;
using EEH.Core.Connections;
using Xunit;

namespace EEH.Tests;

[Collection(SavesCollection.Name)]
public sealed class PlayCommandsTests : IDisposable
{
    public PlayCommandsTests()
    {
        ScratchSaveFixture.CleanDataFolder();
    }

    public void Dispose()
    {
        ScratchSaveFixture.CleanDataFolder();
    }

    private static List<JsonElement> Invoke(TextReader? input, params string[] arguments)
    {
        var writer = new StringWriter();
        Program.Run(arguments, writer, input);
        return writer.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => JsonDocument.Parse(line).RootElement.Clone()).ToList();
    }

    // A fake install the real gate calls patched_verified (the live DLL is the proved build).
    private static FakeGameFixture VerifiedFake(Dictionary<string, object?> control)
    {
        var fake = new FakeGameFixture(control, withRestoration: true);
        fake.Install.WriteGameFile(GameFolderFixture.LivePath, GameFolderFixture.CurrentBuild);
        fake.Install.WriteDeployBackup("20261205_193835", GameFolderFixture.CurrentBuild);
        // Phase 5: the live helper is the shipped one, else the earlier build reads patched_outdated (PatchStateRules Superseded).
        byte[] shipped = File.ReadAllBytes(IlPatcherConnection.ShippedHelperPath);
        fake.Install.WriteGameFile(GameFolderFixture.HelperPath, shipped);
        fake.Install.WriteVerifyRun(GameFolderFixture.CurrentBuild, stagedHelper: shipped);
        return fake;
    }

    private static string Folder(FakeGameFixture fake) => JsonSerializer.Serialize(new Dictionary<string, string> { ["path"] = fake.Folder });

    [Theory]
    [InlineData("play", "{\"dismissDialog\":true,\"bogus\":1}")]
    [InlineData("launch-options", "{\"extra\":true}")]
    [InlineData("graphics-set", "{\"reshade\":true,\"colour\":\"red\"}")]
    [InlineData("gameplay-set", "{\"mode\":\"faithful\",\"colour\":\"red\"}")]
    [InlineData("flag-file", "{\"preset\":\"faithful\",\"colour\":\"red\"}")]
    [InlineData("flags-write", "{\"path\":null,\"colour\":\"red\"}")]
    public void UnknownArgumentsAreRefused(string command, string json)
    {
        JsonElement result = Invoke(null, command, "--json-args", json)[^1];
        Assert.Equal("INVALID_ARGUMENT", result.GetProperty("error").GetProperty("code").GetString());
    }

    // Phase 5: flag-file prints the exact file of a preset, the same bytes Play would write.
    [Fact]
    public void FlagFilePrintsAPresetsExactContent()
    {
        JsonElement result = Invoke(null, "flag-file", "--json-args", "{\"preset\":\"faithful\"}")[^1];
        Assert.True(result.GetProperty("ok").GetBoolean(), result.ToString());
        JsonElement content = result.GetProperty("data").GetProperty("flagFile");
        Assert.Equal("preset:faithful", content.GetProperty("source").GetString());
        Assert.StartsWith("{\n  \"Patch_FinishLevelHelper_GetPartyExp_Rate\": false,", content.GetProperty("content").GetString());
        Assert.Equal(10, content.GetProperty("flags").EnumerateObject().Count());
        Assert.Equal("INVALID_ARGUMENT", Invoke(null, "flag-file", "--json-args", "{\"preset\":\"nope\"}")[^1].GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public void TheListenerCancelsOnlyOnTheForceQuitLine()
    {
        CancellationToken quiet = new StandardInputListener(new StringReader("hello\n\ncancel\n"), StandardInputListener.ForceQuitLine).Start();
        CancellationToken asked = new StandardInputListener(new StringReader("other\n  force-quit  \n"), StandardInputListener.ForceQuitLine).Start();
        Assert.True(asked.WaitHandle.WaitOne(TimeSpan.FromSeconds(5)));
        Assert.False(quiet.WaitHandle.WaitOne(TimeSpan.FromMilliseconds(300)));
    }

    [Fact]
    public void PlayPrintsTheSessionLinesInOrder()
    {
        Assert.SkipWhen(GameProcessConnection.IsAnyRunning(), "an epic.exe is running, so the CLI refuses play with GAME_RUNNING");
        using var fake = VerifiedFake(new Dictionary<string, object?> { ["exitAfterSeconds"] = 1 });
        List<JsonElement> lines = Invoke(null, "play", "--json-args", Folder(fake));
        string[] kinds = lines.Select(line => line.GetProperty("type").GetString() + ":" + (line.TryGetProperty("state", out JsonElement state) ? state.GetString() : "")).ToArray();
        Assert.Equal("progress:", kinds[0]);
        Assert.Equal(["session:starting", "session:running", "session:exited"], kinds.Where(kind => kind.StartsWith("session:")));
        Assert.True(Array.LastIndexOf(kinds, "progress:") < Array.IndexOf(kinds, "session:starting"), string.Join(" ", kinds));
        Assert.Equal("session:exited", kinds[^2]);
        JsonElement result = lines[^1];
        Assert.True(result.GetProperty("ok").GetBoolean(), result.ToString());
        JsonElement session = result.GetProperty("data").GetProperty("session");
        Assert.Equal(("normal", 0, false), (session.GetProperty("ending").GetString(), session.GetProperty("exitCode").GetInt32(), session.GetProperty("sentinelKept").GetBoolean()));
        Assert.Equal(lines.First(line => line.TryGetProperty("processId", out _)).GetProperty("processId").GetInt32(), session.GetProperty("processId").GetInt32());
        Assert.False(SessionConnection.SentinelExists());
    }

    [Fact]
    public async Task AForceQuitLineEndsTheHeldGame()
    {
        Assert.SkipWhen(GameProcessConnection.IsAnyRunning(), "an epic.exe is running, so the CLI refuses play with GAME_RUNNING");
        using var fake = VerifiedFake(new Dictionary<string, object?> { ["ignoreClose"] = true });
        var input = new BlockingReader();
        Task<List<JsonElement>> run = Task.Run(() => Invoke(input, "play", "--json-args", Folder(fake)), TestContext.Current.CancellationToken);
        Assert.NotNull(fake.WaitForEvent("game-window-shown", TimeSpan.FromSeconds(20)));
        input.Send("force-quit");
        List<JsonElement> lines = await run.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        JsonElement session = lines[^1].GetProperty("data").GetProperty("session");
        // Phase 4 fix: a confirmed Force quit removes the sentinel (the user chose to end the game).
        Assert.Equal(("force_quit", false), (session.GetProperty("ending").GetString(), session.GetProperty("sentinelKept").GetBoolean()));
        Assert.False(SessionConnection.SentinelExists());
    }
}
