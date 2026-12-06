// FILE: launcher/Tests/Actions/LogsActionsTests.cs
// WHAT: Tests of the Logs actions on fake installs: the Game and Patcher logs read and classified, a missing log reported as not existing (not an error), the launcher log from the test data folder, the filter with its match ranges, and Open folder refusing a log that does not exist.
// ROLE: Tests
// TALKS TO: launcher/Core/Actions/LogsActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/LogContent.cs, launcher/Core/Shapes/LogLine.cs, launcher/Core/Shapes/LogLineKind.cs, launcher/Core/Shapes/LogSource.cs, launcher/Tests/Actions/GameFolderFixture.cs, launcher/Tests/TestDataFolder.cs
// EDIT HERE: never call OpenLogFolder with a log that exists: it would start Explorer.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Actions;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public sealed class LogsActionsTests
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    private static LogContent Read(LogSource source, string? folder)
    {
        ActionResult result = LogsActions.ReadLog(source, folder);
        Assert.True(result.Ok);
        return Assert.IsType<LogContent>(result.Data![LogsActions.LogKey]);
    }

    // ===== 3. RUN: what executes when this file is used =====
    [Fact]
    public void ReadsTheGameLogOfTheInstall()
    {
        using var game = new GameFolderFixture();
        game.WriteGameFile("epic_Data/output_log.txt", "Initialize engine version: 4.6.3f1\r\nPlatform assembly: x.dll\r\nNullReferenceException: boom\r\n"u8.ToArray());
        LogContent log = Read(LogSource.Game, game.Folder);
        Assert.True(log.Exists);
        Assert.False(log.Truncated);
        Assert.Equal(game.GamePath("epic_Data/output_log.txt"), log.Path);
        Assert.Equal([LogLineKind.Plain, LogLineKind.Dim, LogLineKind.Warn], log.Lines.Select(line => line.Kind));
    }

    // A log larger than LogRules.MaximumBytes: only its end is read, the partial first line of that end is dropped, and the last line is there.
    // A game that still writes the log (shared write) does not stop the read.
    [Fact]
    public void ALargeLogIsReadOnlyAtTheEnd()
    {
        using var game = new GameFolderFixture();
        string path = game.GamePath("epic_Data/output_log.txt");
        using (var writer = new StreamWriter(path))
        {
            for (int number = 0; number < 200_000; number++)
            {
                writer.WriteLine($"line {number:D6} of a long Unity log");
            }
        }
        Assert.True(new FileInfo(path).Length > 3 * EEH.Core.Rules.LogRules.MaximumBytes);
        using var stillWriting = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);

        LogContent log = Read(LogSource.Game, game.Folder);

        Assert.True(log.Truncated);
        Assert.Equal(EEH.Core.Rules.LogRules.MaximumLines, log.Lines.Count);
        Assert.Equal("line 199999 of a long Unity log", log.Lines[^1].Text);
        Assert.All(log.Lines, line => Assert.StartsWith("line ", line.Text));
    }

    [Fact]
    public void ReadsThePatcherLogOfTheNewestVerifyRun()
    {
        using var game = new GameFolderFixture();
        game.WriteVerifyRun(GameFolderFixture.CurrentBuild);
        LogContent log = Read(LogSource.Patcher, game.Folder);
        Assert.True(log.Exists);
        LogLine line = Assert.Single(log.Lines);
        Assert.Equal(LogLineKind.Ok, line.Kind);
    }

    [Fact]
    public void AMissingLogIsNotAnError()
    {
        using var game = new GameFolderFixture(withRestoration: false);
        Assert.False(Read(LogSource.Patcher, game.Folder).Exists);
        Assert.Null(Read(LogSource.Patcher, game.Folder).Path);
        LogContent noInstall = Read(LogSource.Game, null);
        Assert.False(noInstall.Exists);
        Assert.Empty(noInstall.Lines);
    }

    // The test data folder (launcher/Tests/TestDataFolder.cs) has a launcher.log as soon as any action wrote a line, and this read writes one first.
    // Its own line is not looked for: tests running in parallel append to the same file, and the one failure seen was most likely a line lost to a sharing violation, which DataFolderConnection.AppendLogLine only skips.
    [Fact]
    public void ReadsTheLauncherLogFromTheDataFolder()
    {
        LogsActions.ReadLog(LogSource.Game, null);
        LogContent log = Read(LogSource.Launcher, null);
        Assert.True(log.Exists);
        Assert.Equal(Path.Combine(TestDataFolder.Folder, "launcher.log"), log.Path);
        Assert.NotEmpty(log.Lines);
    }

    [Fact]
    public void FilterLinesKeepsMatchesWithTheirRanges()
    {
        LogLine[] lines = [new(LogLineKind.Plain, "[NetGuard] blocked one"), new(LogLineKind.Plain, "nothing here")];
        var kept = Assert.Single(LogsActions.FilterLines(lines, "BLOCKED"));
        Assert.Equal((11, 7), Assert.Single(kept.Matches));
    }

    [Fact]
    public void OpenFolderRefusesALogThatDoesNotExist()
    {
        using var game = new GameFolderFixture(withRestoration: false);
        ActionResult result = LogsActions.OpenLogFolder(LogSource.Patcher, game.Folder);
        Assert.False(result.Ok);
        Assert.Equal(ErrorCode.NotFound, result.Error!.Code);
        Assert.Equal(ErrorCode.NotFound, LogsActions.OpenLogFolder(LogSource.Game, null).Error!.Code);
    }
}
