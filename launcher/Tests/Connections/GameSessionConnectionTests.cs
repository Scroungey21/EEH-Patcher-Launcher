// FILE: launcher/Tests/Connections/GameSessionConnectionTests.cs
// WHAT: Tests the game session connection on the fake test game in a scratch fake install (never the real game): the start with the launch arguments and the install as working folder, the held process id, a normal exit 0 after WM_CLOSE to its window, a Force quit through the held handle (exit code -1 under .NET 10, measured here) that leaves another fake running, Kill after the end refused, a failed start of a program that is not one; and the dialog connection pressing the fake's Play! (the dialog's title named in launcher.log; false without a dialog). Runs in the one-at-a-time saves collection because a running fake epic.exe is visible to every game-running check of the test process.
// ROLE: Tests
// TALKS TO: launcher/Core/Connections/GameSessionConnection.cs, launcher/Core/Connections/GameWindowConnection.cs, launcher/Tests/Actions/FakeGameFixture.cs, launcher/Tests/Actions/GameFolderFixture.cs, launcher/Tests/Actions/SavesCollection.cs, launcher/Tests/TestDataFolder.cs

using System.Text.Json;
using EEH.Core.Connections;
using Xunit;

namespace EEH.Tests;

[Collection(SavesCollection.Name)]
public class GameSessionConnectionTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void StartsWithTheArgumentsAndEndsWithZeroAfterAClose()
    {
        using var fake = new FakeGameFixture(new Dictionary<string, object?> { ["dialog"] = false });
        using GameSessionConnection game = GameSessionConnection.Start(fake.Folder, "-screen-fullscreen 0 -screen-width 1280 -screen-height 720", Now, out string? problem)!;
        Assert.Null(problem);
        JsonElement started = fake.WaitForEvent("started", Patience)!.Value;
        Assert.Equal(game.ProcessId, started.GetProperty("processId").GetInt32());
        Assert.Equal(["-screen-fullscreen", "0", "-screen-width", "1280", "-screen-height", "720"], started.GetProperty("arguments").EnumerateArray().Select(item => item.GetString()!));
        Assert.Equal(Path.GetFullPath(fake.Folder).TrimEnd('\\'), Path.GetFullPath(started.GetProperty("workingDirectory").GetString()!).TrimEnd('\\'), ignoreCase: true);
        Assert.NotNull(fake.WaitForEvent("game-window-shown", Patience));
        Assert.True(FakeGameFixture.PostClose(game.ProcessId));
        Assert.Equal(0, game.WaitForExit(CancellationToken.None));
        Assert.False(game.ForceQuitDone);
        Assert.False(game.Kill());
        Assert.True(game.StartedUtc > Now.AddYears(-1));
    }

    [Fact]
    public void ForceQuitEndsOnlyTheHeldProcess()
    {
        using var fake = new FakeGameFixture(new Dictionary<string, object?> { ["dialog"] = false });
        using var other = new FakeGameFixture(new Dictionary<string, object?> { ["dialog"] = false });
        var bystander = other.StartDirect();
        using GameSessionConnection game = GameSessionConnection.Start(fake.Folder, "", Now, out _)!;
        Assert.NotNull(fake.WaitForEvent("game-window-shown", Patience));
        using var forceQuit = new CancellationTokenSource();
        forceQuit.Cancel();
        int? exitCode = game.WaitForExit(forceQuit.Token);
        Assert.Equal(-1, exitCode);
        Assert.True(game.ForceQuitDone);
        Assert.True(game.HasExited);
        Assert.False(bystander.HasExited);
    }

    [Fact]
    public void WaitForStopsAtTheTimeoutOrTheToken()
    {
        using var fake = new FakeGameFixture(new Dictionary<string, object?> { ["dialog"] = false, ["exitAfterSeconds"] = 1 });
        using GameSessionConnection game = GameSessionConnection.Start(fake.Folder, "", Now, out _)!;
        Assert.False(game.WaitFor(TimeSpan.FromMilliseconds(100), CancellationToken.None));
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.False(game.WaitFor(TimeSpan.FromSeconds(30), stop.Token));
        Assert.True(game.WaitFor(Patience, CancellationToken.None));
        Assert.Equal(0, game.WaitForExit(CancellationToken.None));
    }

    [Fact]
    public void AProgramThatIsNotOneDoesNotStart()
    {
        using var install = new GameFolderFixture(withRestoration: false);
        Assert.Null(GameSessionConnection.Start(install.Folder, "", Now, out string? problem));
        Assert.False(string.IsNullOrEmpty(problem));
    }

    [Fact]
    public void TheDialogsPlayButtonIsPressed()
    {
        using var fake = new FakeGameFixture(new Dictionary<string, object?> { ["exitAfterSeconds"] = 1 });
        using GameSessionConnection game = GameSessionConnection.Start(fake.Folder, "", Now, out _)!;
        Assert.NotNull(fake.WaitForEvent("dialog-shown", Patience));
        Assert.True(GameWindowConnection.PressConfigurationPlay(game.ProcessId));
        Assert.NotNull(fake.WaitForEvent("play-clicked", Patience));
        // Review finding 26: the title is read before BM_CLICK closes the dialog, so the log names it (it used to read dialog "").
        using (var log = new StreamReader(new FileStream(Path.Combine(TestDataFolder.Folder, "launcher.log"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)))
        {
            Assert.Contains($"PressConfigurationPlay: process {game.ProcessId}: dialog \"EEH Fake Game Configuration\", Play! pressed", log.ReadToEnd());
        }
        Assert.Equal(0, game.WaitForExit(CancellationToken.None));
        Assert.False(GameWindowConnection.PressConfigurationPlay(game.ProcessId));
    }

    [Fact]
    public void NoDialogIsNotPressed()
    {
        using var fake = new FakeGameFixture(new Dictionary<string, object?> { ["dialog"] = false });
        using GameSessionConnection game = GameSessionConnection.Start(fake.Folder, "", Now, out _)!;
        Assert.NotNull(fake.WaitForEvent("game-window-shown", Patience));
        Assert.False(GameWindowConnection.PressConfigurationPlay(game.ProcessId));
        Assert.DoesNotContain("play-clicked", fake.EventNames());
        Assert.True(game.Kill());
        Assert.NotNull(game.WaitForExit(CancellationToken.None));
    }
}
