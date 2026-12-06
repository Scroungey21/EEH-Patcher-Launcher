// FILE: launcher/Tests/Actions/PatchLifecycleActionsTests.cs
// WHAT: Tests verify, repair and remove-patch end to end on fake installs with the fake patcher: verify reads only and leaves a record, repair backs up then writes the fresh patch and the shipped helper, remove-patch puts the .orig back as a copy and removes the helper, nothing is written when nothing changes, and every refusal (ORIGINAL_MISSING, PATCHER_MISSING, INVALID_ARGUMENT, PATCH_FAILED, GAME_RUNNING before and after the backup, OPERATION_IN_PROGRESS, BACKUP_FAILED, GAME_WRITE_FAILED, VERIFY_MISMATCH) leaves the game as it was; an earlier unfinished operation's journal survives a clean failure and another install's survives a success; the install lock refuses a second writer; an output folder that is the real Managed behind a junction is refused; stale work folders are swept. The .orig's hash is checked after every action.
// ROLE: Tests
// TALKS TO: launcher/Core/Actions/PatchActions.cs, launcher/Core/Actions/BackupActions.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/GameBackupConnection.cs, launcher/Core/Connections/IlPatcherConnection.cs, launcher/Core/Connections/PatchFolderConnection.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/BackupEntry.cs, launcher/Core/Shapes/BackupKind.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/PatchJournal.cs, launcher/Core/Shapes/PatchOperation.cs, launcher/Core/Shapes/PatchOperationResult.cs, launcher/Core/Shapes/PatchState.cs, launcher/Core/Shapes/PatchStatus.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Shapes/RepairArguments.cs, launcher/Core/Shapes/VerifyArguments.cs, launcher/Core/Shapes/VerifyResult.cs, launcher/Tests/Actions/FakePatcher.cs, launcher/Tests/Actions/GameFolderFixture.cs, launcher/Tests/Actions/PatchLifecycleCollection.cs, launcher/Tests/Actions/ToolsActionsTests.cs

using EEH.Core.Actions;
using EEH.Core.Connections;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

[Collection(PatchLifecycleCollection.Name)]
public class PatchLifecycleActionsTests
{
    private static readonly Func<string, bool> NotRunning = _ => false;

    // Collects progress lines as they are reported (Progress<T> would post them later).
    private sealed class ProgressRecorder : IProgress<ProgressLine>
    {
        public List<ProgressLine> Lines { get; } = [];

        public void Report(ProgressLine value) => Lines.Add(value);
    }

    private static T DataOf<T>(ActionResult result, string key)
    {
        Assert.True(result.Ok, result.Error?.Message);
        return (T)result.Data![key]!;
    }

    private static void AssertFailed(ActionResult result, ErrorCode code)
    {
        Assert.False(result.Ok);
        Assert.Equal(code, result.Error!.Code);
    }

    // The .orig still has its bytes, and no temporary file or journal is left.
    private static void AssertClean(GameFolderFixture game, byte[] original)
    {
        Assert.Equal(GameFolderFixture.Hash(original), game.HashOfGameFile(GameFolderFixture.OriginalPath));
        Assert.Empty(Directory.GetFiles(game.GamePath("epic_Data/Managed"), "*.eeh-writing"));
        Assert.Null(PatchFolderConnection.ReadJournal());
        Assert.Empty(Directory.Exists(PatchFolderConnection.Folder) ? Directory.GetDirectories(PatchFolderConnection.Folder, "work-*") : []);
    }

    private static RepairArguments Repair(GameFolderFixture game) => new(game.Folder);

    private static void UseShippedHelper(GameFolderFixture game) => File.Copy(IlPatcherConnection.ShippedHelperPath, game.GamePath(GameFolderFixture.HelperPath), overwrite: true);

    [Fact]
    public void VerifyOfAMatchingInstallLeavesARecordAndProvesIt()
    {
        (GameFolderFixture game, byte[] original) = FakePatcher.NewGame();
        using GameFolderFixture cleanup = game;
        game.WriteGameFile(GameFolderFixture.LivePath, FakePatcher.FreshOf(original));
        UseShippedHelper(game);
        IReadOnlyDictionary<string, string> before = game.Snapshot();
        var progress = new ProgressRecorder();

        ActionResult result = PatchActions.Verify(new VerifyArguments(game.Folder), progress, FakePatcher.Clean);

        VerifyResult verdict = DataOf<VerifyResult>(result, PatchActions.VerifyKey);
        Assert.True(verdict.PatchedMatchesLive && verdict.HelperMatchesLive && verdict.PatcherRan && verdict.IlValid);
        Assert.Equal(FakePatcher.ShippedIdentity, verdict.PatcherSha256);
        PatchStatus status = DataOf<PatchStatus>(result, PatchActions.PatchKey);
        Assert.Equal(PatchState.PatchedVerified, status.State);
        Assert.NotNull(status.VerifiedUtc);
        Assert.Equal(["patching 0/1", "patching 1/1", "comparing 0/1", "comparing 1/1"], progress.Lines.Select(line => $"{line.Step} {line.Done}/{line.Total}"));
        Assert.Equal(before, game.Snapshot());
        Assert.Equal(PatchState.PatchedVerified, DataOf<PatchStatus>(PatchActions.GetPatchState(game.Folder), PatchActions.PatchKey).State);
        AssertClean(game, original);
    }

    [Fact]
    public void VerifyOfAnotherLiveDllIsOkWithTheDifferenceAndChangesNothing()
    {
        (GameFolderFixture game, byte[] original) = FakePatcher.NewGame();
        using GameFolderFixture cleanup = game;
        IReadOnlyDictionary<string, string> before = game.Snapshot();

        ActionResult result = PatchActions.Verify(new VerifyArguments(game.Folder), null, FakePatcher.Clean);

        VerifyResult verdict = DataOf<VerifyResult>(result, PatchActions.VerifyKey);
        Assert.False(verdict.PatchedMatchesLive);
        Assert.False(verdict.HelperMatchesLive);
        Assert.Equal(PatchState.Modified, DataOf<PatchStatus>(result, PatchActions.PatchKey).State);
        Assert.Equal(before, game.Snapshot());
        AssertClean(game, original);
    }

    [Fact]
    public void VerifyIntoAnOutputFolderKeepsTheFreshPatchThere()
    {
        (GameFolderFixture game, byte[] original) = FakePatcher.NewGame();
        using GameFolderFixture cleanup = game;
        string output = Path.Combine(Path.GetTempPath(), $"eeh-verify-out-{Guid.NewGuid():N}");
        try
        {
            VerifyResult verdict = DataOf<VerifyResult>(PatchActions.Verify(new VerifyArguments(game.Folder, OutputFolder: output), null, FakePatcher.Clean), PatchActions.VerifyKey);

            Assert.Equal(output, verdict.OutputFolder);
            Assert.Equal(FakePatcher.FreshOf(original), File.ReadAllBytes(Path.Combine(output, "Assembly-CSharp.dll")));
            AssertClean(game, original);
        }
        finally
        {
            Directory.Delete(output, recursive: true);
        }
    }

    [Fact]
    public void VerifyRefusesWhatItCannotRunAndWritesNothing()
    {
        (GameFolderFixture game, byte[] original) = FakePatcher.NewGame();
        using GameFolderFixture cleanup = game;
        IReadOnlyDictionary<string, string> before = game.Snapshot();

        AssertFailed(PatchActions.Verify(new VerifyArguments(game.Folder, Patcher: game.GamePath("NoPatcher.exe")), null, FakePatcher.Clean), ErrorCode.PatcherMissing);
        AssertFailed(PatchActions.Verify(new VerifyArguments(game.Folder, Helper: game.GamePath("NoHelper.dll")), null, FakePatcher.Clean), ErrorCode.PatcherMissing);
        AssertFailed(PatchActions.Verify(new VerifyArguments(game.Folder, OutputFolder: game.GamePath("epic_Data/out")), null, FakePatcher.Clean), ErrorCode.InvalidArgument);
        AssertFailed(PatchActions.Verify(new VerifyArguments(game.Folder, OutputFolder: game.Folder), null, FakePatcher.Clean), ErrorCode.InvalidArgument);
        AssertFailed(PatchActions.Verify(new VerifyArguments(game.Folder), null, FakePatcher.NotStarted), ErrorCode.PatchFailed);

        Assert.Equal(before, game.Snapshot());
        AssertClean(game, original);
        File.Delete(game.GamePath(GameFolderFixture.OriginalPath));
        AssertFailed(PatchActions.Verify(new VerifyArguments(game.Folder), null, FakePatcher.Clean), ErrorCode.OriginalMissing);
        AssertFailed(PatchActions.Repair(Repair(game), null, NotRunning, FakePatcher.Clean), ErrorCode.OriginalMissing);
        AssertFailed(PatchActions.RemovePatch(game.Folder, null, NotRunning), ErrorCode.OriginalMissing);
    }

    [Fact]
    public void RepairBacksUpThenWritesTheFreshPatchAndTheShippedHelper()
    {
        (GameFolderFixture game, byte[] original) = FakePatcher.NewGame();
        using GameFolderFixture cleanup = game;
        IReadOnlyDictionary<string, string> before = game.Snapshot();
        var progress = new ProgressRecorder();

        ActionResult result = PatchActions.Repair(Repair(game), progress, NotRunning, FakePatcher.Clean);

        PatchOperationResult operation = DataOf<PatchOperationResult>(result, PatchActions.OperationKey);
        Assert.True(operation.Changed);
        Assert.Equal(PatchOperation.Repair, operation.Operation);
        string id = operation.Backup!.Id;
        Assert.Equal(GameFolderFixture.Hash(GameFolderFixture.EarlierBuild), GameFolderFixture.Hash(File.ReadAllBytes(GameBackupConnection.FilePath(id, "Assembly-CSharp.dll"))));
        Assert.Equal(GameFolderFixture.Hash(GameFolderFixture.HelperBuild), GameFolderFixture.Hash(File.ReadAllBytes(GameBackupConnection.FilePath(id, "EEHOffline.dll"))));
        Assert.Equal(GameFolderFixture.Hash(FakePatcher.FreshOf(original)), game.HashOfGameFile(GameFolderFixture.LivePath));
        Assert.Equal(FakePatcher.ShippedHelperHash, game.HashOfGameFile(GameFolderFixture.HelperPath));
        Assert.Equal(PatchState.PatchedVerified, DataOf<PatchStatus>(result, PatchActions.PatchKey).State);
        Assert.Equal(["patching", "backing-up", "writing", "verifying"], progress.Lines.Select(line => line.Step).Distinct());
        IReadOnlyDictionary<string, string> after = game.Snapshot();
        Assert.Equal(before.Keys.Order(), after.Keys.Order());
        Assert.Equal(2, before.Count(entry => after[entry.Key] != entry.Value));
        AssertClean(game, original);

        PatchOperationResult again = DataOf<PatchOperationResult>(PatchActions.Repair(Repair(game), null, NotRunning, FakePatcher.Clean), PatchActions.OperationKey);

        Assert.False(again.Changed);
        Assert.Null(again.Backup);
        Assert.Equal(after, game.Snapshot());
        AssertClean(game, original);
    }

    [Fact]
    public void RepairAfterAFailedPatchWritesNothing()
    {
        (GameFolderFixture game, byte[] original) = FakePatcher.NewGame();
        using GameFolderFixture cleanup = game;
        IReadOnlyDictionary<string, string> before = game.Snapshot();

        ActionResult result = PatchActions.Repair(Repair(game), null, NotRunning, FakePatcher.Failing);

        AssertFailed(result, ErrorCode.PatchFailed);
        Assert.Contains("Patch_B (method not found)", result.Error!.Message);
        Assert.Equal(before, game.Snapshot());
        Assert.Equal(0, LauncherBackupCount(game));
        AssertClean(game, original);
    }

    [Fact]
    public void RepairRefusesWhileTheGameRunsFromThisInstall()
    {
        (GameFolderFixture game, byte[] original) = FakePatcher.NewGame();
        using GameFolderFixture cleanup = game;
        IReadOnlyDictionary<string, string> before = game.Snapshot();
        var asked = new List<string>();

        ActionResult result = PatchActions.Repair(Repair(game), null, folder => { asked.Add(folder); return true; }, FakePatcher.Clean);

        AssertFailed(result, ErrorCode.GameRunning);
        Assert.Equal([game.Folder], asked);
        Assert.Equal(before, game.Snapshot());
        Assert.Equal(0, LauncherBackupCount(game));
        AssertClean(game, original);
    }

    [Fact]
    public void AGameStartedDuringTheBackupStopsTheWrite()
    {
        (GameFolderFixture game, byte[] original) = FakePatcher.NewGame();
        using GameFolderFixture cleanup = game;
        IReadOnlyDictionary<string, string> before = game.Snapshot();
        int calls = 0;

        ActionResult result = PatchActions.RemovePatch(game.Folder, null, _ => ++calls > 1);

        AssertFailed(result, ErrorCode.GameRunning);
        Assert.Equal(2, calls);
        Assert.Equal(before, game.Snapshot());
        Assert.Equal(1, LauncherBackupCount(game));
        AssertClean(game, original);
    }

    [Fact]
    public void ASecondOperationIsRefusedWhileTheLockIsHeld()
    {
        (GameFolderFixture game, byte[] original) = FakePatcher.NewGame();
        using GameFolderFixture cleanup = game;
        IReadOnlyDictionary<string, string> before = game.Snapshot();

        using (IDisposable? held = PatchFolderConnection.LockOperation())
        {
            Assert.NotNull(held);
            AssertFailed(PatchActions.RemovePatch(game.Folder, null, NotRunning), ErrorCode.OperationInProgress);
            AssertFailed(PatchActions.Repair(Repair(game), null, NotRunning, FakePatcher.Clean), ErrorCode.OperationInProgress);
        }

        Assert.Equal(before, game.Snapshot());
        AssertClean(game, original);
    }

    [Fact]
    public void RemovePatchCopiesTheOriginalBackAndRemovesTheHelper()
    {
        (GameFolderFixture game, byte[] original) = FakePatcher.NewGame();
        using GameFolderFixture cleanup = game;

        ActionResult result = PatchActions.RemovePatch(game.Folder, null, NotRunning);

        PatchOperationResult operation = DataOf<PatchOperationResult>(result, PatchActions.OperationKey);
        Assert.True(operation.Changed);
        Assert.Equal(GameFolderFixture.Hash(original), game.HashOfGameFile(GameFolderFixture.LivePath));
        Assert.Null(game.HashOfGameFile(GameFolderFixture.HelperPath));
        Assert.Equal(PatchState.Original, DataOf<PatchStatus>(result, PatchActions.PatchKey).State);
        Assert.Equal(GameFolderFixture.Hash(GameFolderFixture.HelperBuild), GameFolderFixture.Hash(File.ReadAllBytes(GameBackupConnection.FilePath(operation.Backup!.Id, "EEHOffline.dll"))));
        AssertClean(game, original);

        PatchOperationResult again = DataOf<PatchOperationResult>(PatchActions.RemovePatch(game.Folder, null, NotRunning), PatchActions.OperationKey);

        Assert.False(again.Changed);
        Assert.Equal(1, LauncherBackupCount(game));
        AssertClean(game, original);
    }

    [Fact]
    public void AWrongHashAfterWritingPutsTheFilesBack()
    {
        (GameFolderFixture game, byte[] original) = FakePatcher.NewGame();
        using GameFolderFixture cleanup = game;
        IReadOnlyDictionary<string, string> before = game.Snapshot();

        ActionResult result = PatchActions.Repair(Repair(game), null, NotRunning, FakePatcher.Lying);

        AssertFailed(result, ErrorCode.VerifyMismatch);
        Assert.Contains("The files were put back from backup", result.Error!.Message);
        Assert.Equal(before, game.Snapshot());
        AssertClean(game, original);
    }

    [Fact]
    public void AHelperHeldOpenFailsTheWriteAndTheDllIsPutBack()
    {
        (GameFolderFixture game, byte[] original) = FakePatcher.NewGame();
        using GameFolderFixture cleanup = game;
        IReadOnlyDictionary<string, string> before = game.Snapshot();
        ActionResult result;

        using (new FileStream(game.GamePath(GameFolderFixture.HelperPath), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            result = PatchActions.Repair(Repair(game), null, NotRunning, FakePatcher.Clean);
        }

        AssertFailed(result, ErrorCode.GameWriteFailed);
        Assert.Contains("EEHOffline.dll could not be written", result.Error!.Message);
        Assert.Contains("The files were put back from backup", result.Error.Message);
        Assert.Equal(before, game.Snapshot());
        AssertClean(game, original);
    }

    [Fact]
    public void ABackupThatCannotBeWrittenStopsBeforeTheGame()
    {
        (GameFolderFixture game, byte[] original) = FakePatcher.NewGame();
        using GameFolderFixture cleanup = game;
        IReadOnlyDictionary<string, string> before = game.Snapshot();
        string root = GameBackupConnection.BackupRoot;
        string aside = root + $".aside-{Guid.NewGuid():N}";
        bool moved = Directory.Exists(root);
        if (moved)
        {
            Directory.Move(root, aside);
        }
        Directory.CreateDirectory(Path.GetDirectoryName(root)!);
        File.WriteAllText(root, "a file where the backups folder should be");
        try
        {
            AssertFailed(PatchActions.RemovePatch(game.Folder, null, NotRunning), ErrorCode.BackupFailed);
        }
        finally
        {
            File.Delete(root);
            if (moved)
            {
                Directory.Move(aside, root);
            }
        }

        Assert.Equal(before, game.Snapshot());
        AssertClean(game, original);
    }

    [Fact]
    public void ALeftJournalIsInterruptedUntilTheNextOperation()
    {
        (GameFolderFixture game, byte[] original) = FakePatcher.NewGame();
        using GameFolderFixture cleanup = game;
        var journal = new PatchJournal(PatchOperation.Repair, game.Folder, "20261206_140301", "writing", DateTimeOffset.UtcNow, 1, []);
        try
        {
            Assert.True(PatchFolderConnection.WriteJournal(journal with { InstallFolder = Path.GetTempPath() }));
            Assert.Null(DataOf<PatchStatus>(PatchActions.GetPatchState(game.Folder), PatchActions.PatchKey).Interrupted);
            Assert.True(PatchFolderConnection.WriteJournal(journal));

            PatchStatus interrupted = DataOf<PatchStatus>(PatchActions.GetPatchState(game.Folder), PatchActions.PatchKey);

            Assert.Equal(PatchOperation.Repair, interrupted.Interrupted!.Operation);
            Assert.Contains("An earlier repair did not finish", interrupted.Reason);
            Assert.Contains("Its backup is 20261206_140301", interrupted.Reason);

            PatchStatus after = DataOf<PatchStatus>(PatchActions.RemovePatch(game.Folder, null, NotRunning), PatchActions.PatchKey);

            Assert.Null(after.Interrupted);
            Assert.DoesNotContain("did not finish", after.Reason);
            AssertClean(game, original);
        }
        finally
        {
            PatchFolderConnection.DeleteJournal();
        }
    }

    [Fact]
    public void AnInterruptedJournalSurvivesAnOperationThatFailsCleanly()
    {
        (GameFolderFixture game, byte[] original) = FakePatcher.NewGame();
        using GameFolderFixture cleanup = game;
        var journal = new PatchJournal(PatchOperation.Rollback, game.Folder, "20261206_140301", "writing", DateTimeOffset.UtcNow, 1, []);
        try
        {
            Assert.True(PatchFolderConnection.WriteJournal(journal));

            AssertFailed(PatchActions.Repair(Repair(game), null, NotRunning, FakePatcher.Failing), ErrorCode.PatchFailed);

            PatchJournal? kept = PatchFolderConnection.ReadJournal();
            Assert.Equal((PatchOperation.Rollback, "20261206_140301", game.Folder), (kept!.Operation, kept.BackupId, kept.InstallFolder));
            PatchStatus status = DataOf<PatchStatus>(PatchActions.GetPatchState(game.Folder), PatchActions.PatchKey);
            Assert.Equal(PatchOperation.Rollback, status.Interrupted!.Operation);
        }
        finally
        {
            PatchFolderConnection.DeleteJournal();
        }
        AssertClean(game, original);
    }

    [Fact]
    public void AnotherInstallsJournalSurvivesASuccessfulOperationHere()
    {
        (GameFolderFixture game, byte[] original) = FakePatcher.NewGame();
        using GameFolderFixture cleanup = game;
        string elsewhere = Path.Combine(Path.GetTempPath(), $"eeh-other-install-{Guid.NewGuid():N}");
        var journal = new PatchJournal(PatchOperation.Repair, elsewhere, "20261206_140301", "writing", DateTimeOffset.UtcNow, 1, []);
        try
        {
            Assert.True(PatchFolderConnection.WriteJournal(journal));

            DataOf<PatchOperationResult>(PatchActions.RemovePatch(game.Folder, null, NotRunning), PatchActions.OperationKey);

            Assert.Equal(elsewhere, PatchFolderConnection.ReadJournal()?.InstallFolder);
        }
        finally
        {
            PatchFolderConnection.DeleteJournal();
        }
        AssertClean(game, original);
    }

    [Fact]
    public void TheInstallLockHeldElsewhereRefusesAWrite()
    {
        (GameFolderFixture game, byte[] original) = FakePatcher.NewGame();
        using GameFolderFixture cleanup = game;
        IReadOnlyDictionary<string, string> before = game.Snapshot();

        using (IDisposable? held = PatchFolderConnection.LockInstall(FileSystemConnection.FinalPath(game.Folder)))
        {
            Assert.NotNull(held);
            AssertFailed(PatchActions.RemovePatch(game.Folder, null, NotRunning), ErrorCode.OperationInProgress);
        }

        Assert.Equal(before, game.Snapshot());
        DataOf<PatchOperationResult>(PatchActions.RemovePatch(game.Folder, null, NotRunning), PatchActions.OperationKey);
        AssertClean(game, original);
    }

    // Managed is a junction to a folder outside the install (built in this test's own folder, never a real install): verify must not write into that
    // folder, by either name, because IlPatcher would then replace the live Assembly-CSharp.dll.
    [Fact]
    public void VerifyRefusesAnOutputFolderThatIsTheRealManagedBehindAJunction()
    {
        string parent = Path.Combine(Path.GetTempPath(), $"eeh-junction-{Guid.NewGuid():N}");
        Directory.CreateDirectory(parent);
        var game = new GameFolderFixture(withRestoration: false, parent: parent);
        string managed = game.GamePath("epic_Data/Managed");
        string real = Path.Combine(parent, "RealManaged");
        Directory.Move(managed, real);
        try
        {
            Assert.SkipUnless(ToolsActionsTests.MakeJunction(managed, real), "A directory junction could not be made here; the junction check was not run.");
            IReadOnlyDictionary<string, string> before = game.Snapshot();
            var beforeReal = Directory.GetFiles(real).ToDictionary(path => path, path => GameFolderFixture.Hash(File.ReadAllBytes(path)));

            AssertFailed(PatchActions.Verify(new VerifyArguments(game.Folder, OutputFolder: real), null, FakePatcher.Clean), ErrorCode.InvalidArgument);
            AssertFailed(PatchActions.Verify(new VerifyArguments(game.Folder, OutputFolder: Path.Combine(real, "out")), null, FakePatcher.Clean), ErrorCode.InvalidArgument);

            Assert.Equal(before, game.Snapshot());
            Assert.Equal(beforeReal, Directory.GetFiles(real).ToDictionary(path => path, path => GameFolderFixture.Hash(File.ReadAllBytes(path))));
        }
        finally
        {
            if (Directory.Exists(managed))
            {
                Directory.Delete(managed);
            }
            Directory.Delete(parent, recursive: true);
        }
    }

    [Fact]
    public void AStaleWorkFolderIsSweptAndAFreshOneIsKept()
    {
        (GameFolderFixture game, byte[] original) = FakePatcher.NewGame();
        using GameFolderFixture cleanup = game;
        string stale = PatchFolderConnection.WorkFolderPath("work-20200101-000000-0123abcd");
        string fresh = PatchFolderConnection.WorkFolderPath($"work-{DateTime.Now:yyyyMMdd-HHmmss}-0123abcd");
        string other = PatchFolderConnection.WorkFolderPath("work-keep-me");
        Directory.CreateDirectory(stale);
        File.WriteAllText(Path.Combine(stale, "Assembly-CSharp.dll"), "left by a killed run");
        Directory.CreateDirectory(fresh);
        Directory.CreateDirectory(other);
        try
        {
            DataOf<VerifyResult>(PatchActions.Verify(new VerifyArguments(game.Folder), null, FakePatcher.Clean), PatchActions.VerifyKey);

            Assert.False(Directory.Exists(stale));
            Assert.True(Directory.Exists(fresh));
            Assert.True(Directory.Exists(other));
        }
        finally
        {
            foreach (string folder in new[] { stale, fresh, other }.Where(Directory.Exists))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
        AssertClean(game, original);
    }

    // How many launcher backups list-backups shows for this install.
    private static int LauncherBackupCount(GameFolderFixture game) =>
        DataOf<IReadOnlyList<BackupEntry>>(BackupActions.ListBackups(game.Folder), BackupActions.BackupsKey).Count(entry => entry.Kind == BackupKind.Launcher);
}
