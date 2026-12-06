// FILE: launcher/Tests/Actions/ToolsActionsTests.cs
// WHAT: Tests extract-art on fake installs and temporary art folders: the refusals (also through a junction into the game), the lock that keeps a second run out, the sweep of stale staging folders, a missing Python, the bridge's own refusals (skipped when Python is absent), and that a failed run leaves the old art untouched and removes its staging folder.
// ROLE: Tests
// TALKS TO: launcher/Core/Actions/ToolsActions.cs, launcher/Core/Connections/UnityPyConnection.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/ExtractArtArguments.cs, launcher/Tests/Actions/GameFolderFixture.cs

using EEH.Core.Actions;
using EEH.Core.Connections;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public sealed class ToolsActionsTests : IDisposable
{
    private const string NoPython = "eeh-no-such-python";
    private readonly string root = Path.Combine(Path.GetTempPath(), $"eeh-art-test-{Guid.NewGuid():N}");

    private string ArtFolder => Path.Combine(root, "art");

    // The old art a failed run must leave alone.
    private void WriteOldArt()
    {
        Directory.CreateDirectory(ArtFolder);
        File.WriteAllText(Path.Combine(ArtFolder, "key-art.jpg"), "old art");
    }

    private void AssertOldArtUntouched()
    {
        Assert.Equal(["key-art.jpg"], Directory.GetFiles(ArtFolder).Select(Path.GetFileName));
        Assert.Equal("old art", File.ReadAllText(Path.Combine(ArtFolder, "key-art.jpg")));
        Assert.Equal(["art"], Directory.GetDirectories(root).Select(Path.GetFileName));
    }

    private static void SkipWithoutPython(ActionResult result)
    {
        Assert.SkipWhen(result.Error?.Code is ErrorCode.PythonMissing, "No Python on this machine; the bridge's own checks were not run.");
    }

    [Fact]
    public void AMissingInstallIsInstallNotFound()
    {
        string missing = Path.Combine(Path.GetTempPath(), $"eeh-missing-{Guid.NewGuid():N}");

        ActionResult result = ToolsActions.ExtractArt(new ExtractArtArguments(missing, null, ArtFolder), null);

        Assert.Equal(ErrorCode.InstallNotFound, result.Error!.Code);
        Assert.False(Directory.Exists(root));
    }

    [Fact]
    public void AnArtFolderInsideTheGameFolderIsRefusedBeforeAnythingIsWritten()
    {
        using var game = new GameFolderFixture();
        string inside = Path.Combine(game.Folder, "epic_Data", "art");

        ActionResult result = ToolsActions.ExtractArt(new ExtractArtArguments(game.Folder, null, inside), null);

        Assert.Equal(ErrorCode.InvalidArgument, result.Error!.Code);
        Assert.Empty(Directory.GetDirectories(game.Folder, "art*", SearchOption.AllDirectories));
    }

    // The fixture is built inside this test's own folder, so even a regression could only move that disposable folder.
    [Fact]
    public void AnArtFolderThatHoldsTheGameFolderIsRefusedBeforeAnythingMoves()
    {
        using var game = new GameFolderFixture(parent: root);

        ActionResult result = ToolsActions.ExtractArt(new ExtractArtArguments(game.Folder, null, root), null);

        Assert.Equal(ErrorCode.InvalidArgument, result.Error!.Code);
        Assert.True(File.Exists(game.GamePath("epic.exe")));
        Assert.Equal([Path.GetFileName(root)], Directory.GetDirectories(Path.GetDirectoryName(root)!, Path.GetFileName(root) + "*").Select(Path.GetFileName));
    }

    // An art folder reached through a junction into a (fake) game folder: refused by the resolved-path check before any staging folder exists.
    // The junction points at a fixture inside this test's own folder, never at a real install; it is removed as a link, never followed.
    [Fact]
    public void AnArtFolderThroughAJunctionIntoTheGameIsRefusedBeforeAnythingIsCreated()
    {
        using var game = new GameFolderFixture(parent: root);
        string junction = Path.Combine(root, "jx");
        Assert.SkipUnless(MakeJunction(junction, game.Folder), "A directory junction could not be made here; the resolved-path check was not run.");
        try
        {
            using var watcher = new FileSystemWatcher(game.Folder) { IncludeSubdirectories = true, EnableRaisingEvents = true };
            var created = new List<string>();
            watcher.Created += (_, change) => { lock (created) { created.Add(change.FullPath); } };

            ActionResult result = ToolsActions.ExtractArt(new ExtractArtArguments(game.Folder, null, Path.Combine(junction, "art")), null, NoPython);

            Assert.Equal(ErrorCode.InvalidArgument, result.Error!.Code);
            Thread.Sleep(200);
            lock (created)
            {
                Assert.Empty(created);
            }
            Assert.Empty(Directory.GetFileSystemEntries(game.Folder, "art*", SearchOption.AllDirectories));
        }
        finally
        {
            Directory.Delete(junction);
        }
    }

    // Also used by PatchLifecycleActionsTests (a Managed folder reached through a junction).
    internal static bool MakeJunction(string link, string target)
    {
        var start = new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
        using var process = System.Diagnostics.Process.Start(start)!;
        process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return process.ExitCode == 0 && Directory.Exists(link);
    }

    // A second extract-art on the same art folder while the first holds its lock: refused at once, the old art untouched, no staging folder.
    [Fact]
    public void ASecondRunWhileTheLockIsHeldIsRefused()
    {
        using var game = new GameFolderFixture();
        WriteOldArt();
        using (DataFolderConnection.LockArtFolder(ArtFolder))
        {
            ActionResult result = ToolsActions.ExtractArt(new ExtractArtArguments(game.Folder, null, ArtFolder), null, NoPython);

            Assert.Equal(ErrorCode.ArtExtractionFailed, result.Error!.Code);
            Assert.Contains("already writing", result.Error.Message);
        }
        AssertOldArtUntouched();
    }

    // A staging folder left by a killed run (older than the run limit) is swept at the next run; a recent one (perhaps another run's) stays.
    [Fact]
    public void AStaleStagingFolderIsSweptAndARecentOneStays()
    {
        using var game = new GameFolderFixture();
        WriteOldArt();
        string stale = Directory.CreateDirectory(ArtFolder + ".staging-20200101-000000-deadbeef").FullName;
        string recent = Directory.CreateDirectory(ArtFolder + ".staging-20991231-000000-cafebabe").FullName;
        Directory.SetLastWriteTimeUtc(stale, DateTime.UtcNow - UnityPyConnection.RunLimit - TimeSpan.FromMinutes(1));

        ActionResult result = ToolsActions.ExtractArt(new ExtractArtArguments(game.Folder, null, ArtFolder), null, NoPython);

        Assert.Equal(ErrorCode.PythonMissing, result.Error!.Code);
        Assert.False(Directory.Exists(stale));
        Assert.True(Directory.Exists(recent));
    }

    [Theory]
    [InlineData("art")]
    [InlineData("art.previous")]
    public void AFolderThatHoldsMoreThanArtIsNeverReplaced(string folderName)
    {
        using var game = new GameFolderFixture();
        WriteOldArt();
        string other = Path.Combine(root, folderName, "notes.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(other)!);
        File.WriteAllText(other, "not art");

        ActionResult result = ToolsActions.ExtractArt(new ExtractArtArguments(game.Folder, null, ArtFolder), null, NoPython);

        Assert.Equal(ErrorCode.InvalidArgument, result.Error!.Code);
        Assert.Equal("not art", File.ReadAllText(other));
        Assert.DoesNotContain(Directory.GetDirectories(root), folder => folder.Contains(".staging-", StringComparison.Ordinal));
    }

    [Fact]
    public void WithoutPythonTheResultIsPythonMissingAndTheOldArtStays()
    {
        using var game = new GameFolderFixture();
        WriteOldArt();

        ActionResult result = ToolsActions.ExtractArt(new ExtractArtArguments(game.Folder, null, ArtFolder), null, NoPython);

        Assert.Equal(ErrorCode.PythonMissing, result.Error!.Code);
        AssertOldArtUntouched();
    }

    [Fact]
    public void AnExplicitInterpreterThatCannotStartIsPythonMissing()
    {
        ActionResult result = UnityPyConnection.RunArtBridge(root, Path.Combine(root, "out"), null, null, NoPython);

        Assert.Equal(ErrorCode.PythonMissing, result.Error!.Code);
    }

    [Fact]
    public void TheBridgeRefusesAnOutputInsideTheGameFolder()
    {
        using var game = new GameFolderFixture();
        string output = Path.Combine(game.Folder, "art-output");

        ActionResult result = UnityPyConnection.RunArtBridge(Path.Combine(game.Folder, "epic_Data"), output, null, null);

        SkipWithoutPython(result);
        Assert.Equal(ErrorCode.InvalidArgument, result.Error!.Code);
        Assert.False(Directory.Exists(output));
    }

    [Fact]
    public void TheBridgeRefusesAnOutputThatIsNotEmpty()
    {
        using var game = new GameFolderFixture();
        WriteOldArt();

        ActionResult result = UnityPyConnection.RunArtBridge(Path.Combine(game.Folder, "epic_Data"), ArtFolder, null, null);

        SkipWithoutPython(result);
        Assert.Equal(ErrorCode.InvalidArgument, result.Error!.Code);
        AssertOldArtUntouched();
    }

    // The fixture's sharedassets0.assets is not a Unity file, so the bridge fails (no texture, or UnityPy missing); the old art must survive.
    [Fact]
    public void AFailedExtractionLeavesTheOldArtAndRemovesItsStagingFolder()
    {
        using var game = new GameFolderFixture();
        WriteOldArt();

        ActionResult result = ToolsActions.ExtractArt(new ExtractArtArguments(game.Folder, Path.Combine(root, "no-upscaled"), ArtFolder), null);

        SkipWithoutPython(result);
        Assert.False(result.Ok);
        AssertOldArtUntouched();
    }

    [Fact]
    public void MissingArtListsEveryExpectedFileWhenTheTestDataFolderHasNoArt()
    {
        var missing = (IReadOnlyList<string>)ToolsActions.MissingArt().Data![ToolsActions.MissingKey]!;

        Assert.Equal(8, missing.Count);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(root, recursive: true);
        }
        catch (DirectoryNotFoundException)
        {
        }
    }
}
