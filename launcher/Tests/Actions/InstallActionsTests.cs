// FILE: launcher/Tests/Actions/InstallActionsTests.cs
// WHAT: Tests detect, check-files and Remember on fake installs in temporary folders (never Detect(null), which would read the real settings and the registry).
// ROLE: Tests
// TALKS TO: launcher/Core/Actions/InstallActions.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/Install.cs, launcher/Core/Shapes/InstallSource.cs, launcher/Core/Shapes/FileCheckResult.cs, launcher/Core/Shapes/FileDifferenceKind.cs, launcher/Core/Shapes/FileOwner.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Tests/Actions/GameFolderFixture.cs, launcher/Tests/TestDataFolder.cs

using EEH.Core.Actions;
using EEH.Core.Connections;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public class InstallActionsTests
{
    private sealed class ListProgress : IProgress<ProgressLine>
    {
        public List<ProgressLine> Lines { get; } = [];

        public void Report(ProgressLine value) => Lines.Add(value);
    }

    private static T DataOf<T>(ActionResult result, string key) => (T)result.Data![key]!;

    [Fact]
    public void DetectFindsTheFolderAndReadsItsEngineLine()
    {
        using var game = new GameFolderFixture();

        ActionResult result = InstallActions.Detect(game.Folder + Path.DirectorySeparatorChar);

        Assert.True(result.Ok);
        Install install = DataOf<Install>(result, InstallActions.InstallKey);
        Assert.Equal(new Install(game.Folder, InstallSource.Argument, "4.6.3f1", 32, game.Restoration), install);
    }

    [Fact]
    public void DetectWithoutRestorationHasNoRestorationFolder()
    {
        using var game = new GameFolderFixture(withRestoration: false);

        Install install = DataOf<Install>(InstallActions.Detect(game.Folder), InstallActions.InstallKey);

        Assert.Null(install.RestorationFolder);
    }

    [Fact]
    public void DetectOnAFolderWithoutTheGameIsInstallNotFound()
    {
        string missing = Path.Combine(Path.GetTempPath(), $"eeh-missing-{Guid.NewGuid():N}");

        ActionResult result = InstallActions.Detect(missing);

        Assert.False(result.Ok);
        Assert.Equal(ErrorCode.InstallNotFound, result.Error!.Code);
        Assert.Equal($"There is no epic.exe and epic_Data folder in {missing}.", result.Error.Message);
    }

    [Fact]
    public void AnEmptyPathIsInvalid()
    {
        Assert.Equal(ErrorCode.InvalidArgument, InstallActions.Detect("   ").Error!.Code);
    }

    [Fact]
    public void CheckFilesSplitsTheDifferencesAndReportsProgress()
    {
        using var game = new GameFolderFixture();
        game.WriteGameFile(GameFolderFixture.LivePath, GameFolderFixture.CurrentBuild);
        game.WriteGameFile("epic_Data/output_log.txt", "a later run\n"u8.ToArray());
        game.WriteGameFile("epic_Data/sharedassets0.assets", "changed by hand"u8.ToArray());
        File.Delete(game.GamePath("epic_Data/level0"));
        var progress = new ListProgress();

        ActionResult result = InstallActions.CheckFiles(game.Folder, progress, TestContext.Current.CancellationToken);

        Assert.True(result.Ok);
        FileCheckResult files = DataOf<FileCheckResult>(result, InstallActions.FilesKey);
        int total = GameFolderFixture.BaselinePaths.Length;
        Assert.Equal((GameFolderFixture.BaselineName, total, total - 4), (files.Baseline, files.Checked, files.Unchanged));
        Assert.Equal([GameFolderFixture.LivePath], files.Expected.Select(difference => difference.Path));
        Assert.Equal(FileOwner.Patch, files.Expected[0].Owner);
        Assert.Equal(GameFolderFixture.Hash(GameFolderFixture.CurrentBuild), files.Expected[0].ActualSha256);
        Assert.Equal(["epic_Data/output_log.txt"], files.Volatile.Select(difference => difference.Path));
        Assert.Equal([("epic_Data/level0", FileDifferenceKind.Missing), ("epic_Data/sharedassets0.assets", FileDifferenceKind.Changed)],
            files.Unexpected.Select(difference => (difference.Path, difference.Kind)));
        Assert.Equal(total + 1, progress.Lines.Count);
        Assert.Equal(new ProgressLine("hashing", 0, total), progress.Lines[0]);
        Assert.Equal(new ProgressLine("hashing", total, total), progress.Lines[^1]);
    }

    [Fact]
    public void CheckFilesWithoutRestorationIsBaselineMissing()
    {
        using var game = new GameFolderFixture(withRestoration: false);

        Assert.Equal(ErrorCode.BaselineMissing, InstallActions.CheckFiles(game.Folder, null, TestContext.Current.CancellationToken).Error!.Code);
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("{\"path\":\"epic.exe\"}")]
    [InlineData("[]")]
    [InlineData("[{\"path\":\"re-agent.yaml\",\"size\":1,\"sha256\":\"B1FE16AB7CD4E50645F21EAC5E01959625D7B4AE07B2433C250B3669CF5DE3B2\"}]")]
    [InlineData("[{\"path\":\"../outside.txt\",\"size\":1,\"sha256\":\"B1FE16AB7CD4E50645F21EAC5E01959625D7B4AE07B2433C250B3669CF5DE3B2\"}]")]
    public void AnUnusableManifestIsBaselineInvalid(string manifest)
    {
        using var game = new GameFolderFixture();
        game.WriteBaselineText(manifest);

        Assert.Equal(ErrorCode.BaselineInvalid, InstallActions.CheckFiles(game.Folder, null, TestContext.Current.CancellationToken).Error!.Code);
    }

    // A JSON null row used to crash with INTERNAL; it is BASELINE_INVALID naming the row.
    [Fact]
    public void ANullManifestRowIsBaselineInvalid()
    {
        using var game = new GameFolderFixture();
        game.WriteBaselineText("[null]");

        ActionResult result = InstallActions.CheckFiles(game.Folder, null, TestContext.Current.CancellationToken);

        Assert.Equal(ErrorCode.BaselineInvalid, result.Error!.Code);
        Assert.Contains("row 1", result.Error.Message);
    }

    // A missing EEHOffline.dll breaks the patched game: it is unexpected, never "only files owned by the patch differ".
    [Fact]
    public void AMissingHelperIsUnexpected()
    {
        using var game = new GameFolderFixture();
        File.Delete(game.GamePath("epic_Data/Managed/EEHOffline.dll"));

        FileCheckResult files = DataOf<FileCheckResult>(InstallActions.CheckFiles(game.Folder, null, TestContext.Current.CancellationToken), InstallActions.FilesKey);

        Assert.Equal([("epic_Data/Managed/EEHOffline.dll", FileDifferenceKind.Missing)], files.Unexpected.Select(difference => (difference.Path, difference.Kind)));
    }

    // A file held open with no sharing by another program is "unreadable", not "missing".
    [Fact]
    public void ALockedFileIsUnreadableNotMissing()
    {
        using var game = new GameFolderFixture();
        using (new FileStream(game.GamePath("epic_Data/level0"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            FileCheckResult files = DataOf<FileCheckResult>(InstallActions.CheckFiles(game.Folder, null, TestContext.Current.CancellationToken), InstallActions.FilesKey);

            Assert.Equal([("epic_Data/level0", FileDifferenceKind.Unreadable)], files.Unexpected.Select(difference => (difference.Path, difference.Kind)));
        }
    }

    // A cancelled token stops the check before the next file with CANCELLED; nothing is hashed after it.
    [Fact]
    public void ACancelledCheckStopsWithCancelled()
    {
        using var game = new GameFolderFixture();
        using var stop = new CancellationTokenSource();
        var progress = new ListProgress();
        stop.Cancel();

        ActionResult result = InstallActions.CheckFiles(game.Folder, progress, stop.Token);

        Assert.Equal(ErrorCode.Cancelled, result.Error!.Code);
        Assert.Empty(progress.Lines);
    }

    [Fact]
    public void RememberWritesTheFolderIntoTheTestDataFolderOnly()
    {
        using var game = new GameFolderFixture();

        ActionResult result = InstallActions.Remember(game.Folder);

        Assert.True(result.Ok);
        Assert.Equal(Path.GetFullPath(TestDataFolder.Folder), DataFolderConnection.Root);
        Assert.Equal(game.Folder, DataFolderConnection.ReadSettings().GameFolder);
        Assert.True(File.Exists(Path.Combine(TestDataFolder.Folder, "settings.json")));
        Assert.False(File.Exists(Path.Combine(TestDataFolder.Folder, "settings.json.writing")));
    }

    [Fact]
    public void RememberRefusesAFolderWithoutTheGame()
    {
        string missing = Path.Combine(Path.GetTempPath(), $"eeh-missing-{Guid.NewGuid():N}");

        Assert.Equal(ErrorCode.InstallNotFound, InstallActions.Remember(missing).Error!.Code);
    }
}
