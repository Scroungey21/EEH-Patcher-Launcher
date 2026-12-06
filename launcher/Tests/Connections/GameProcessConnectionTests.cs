// FILE: launcher/Tests/Connections/GameProcessConnectionTests.cs
// WHAT: Tests the game-running check with a harmless stand-in: a copy of cmd.exe named eehfakegame.exe in a temporary folder, waiting on "pause" with redirected input, is found running from its own folder and not from another; only that process is stopped afterwards. Also the path comparison, where an unreadable path counts as running.
// ROLE: Tests
// TALKS TO: launcher/Core/Connections/GameProcessConnection.cs

using System.Diagnostics;
using EEH.Core.Connections;
using Xunit;

namespace EEH.Tests;

public class GameProcessConnectionTests
{
    private const string StandInName = "eehfakegame";

    [Fact]
    public void AStandInIsRunningFromItsOwnFolderOnly()
    {
        string folder = Path.Combine(Path.GetTempPath(), $"eeh-process-{Guid.NewGuid():N}");
        string other = Path.Combine(Path.GetTempPath(), $"eeh-process-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        Directory.CreateDirectory(other);
        string program = Path.Combine(folder, StandInName + ".exe");
        File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), program);
        File.Copy(program, Path.Combine(other, StandInName + ".exe"));
        Process? started = null;
        try
        {
            Assert.False(GameProcessConnection.IsRunningFrom(folder, StandInName));
            started = Process.Start(new ProcessStartInfo(program, "/c pause") { UseShellExecute = false, RedirectStandardInput = true, CreateNoWindow = true })!;

            Assert.True(GameProcessConnection.IsRunningFrom(folder, StandInName));
            Assert.True(GameProcessConnection.IsRunningFrom(folder.ToUpperInvariant() + "\\", StandInName));
            Assert.False(GameProcessConnection.IsRunningFrom(other, StandInName));
        }
        finally
        {
            if (started is not null)
            {
                started.Kill();
                started.WaitForExit();
                started.Dispose();
            }
            RemoveQuietly(folder);
            RemoveQuietly(other);
        }
    }

    // Best-effort clean-up of a temporary folder: a virus scanner may still hold the copied program for a moment after the process ended.
    private static void RemoveQuietly(string folder)
    {
        try
        {
            Directory.Delete(folder, recursive: true);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
        }
    }

    [Fact]
    public void NoProcessOfThatNameIsNotRunning()
    {
        Assert.False(GameProcessConnection.IsRunningFrom(Path.GetTempPath(), "eeh-no-such-program"));
    }

    [Fact]
    public void AnUnreadablePathCountsAsRunning()
    {
        Assert.True(GameProcessConnection.IsSameProgram(null, "C:\\Game\\epic.exe"));
        Assert.False(GameProcessConnection.IsSameProgram("C:\\Other\\epic.exe", "C:\\Game\\epic.exe"));
        Assert.True(GameProcessConnection.IsSameProgram("c:\\game\\EPIC.exe", "C:\\Game\\epic.exe"));
    }
}
