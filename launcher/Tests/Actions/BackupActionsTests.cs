// FILE: launcher/Tests/Actions/BackupActionsTests.cs
// WHAT: Tests list-backups and rollback end to end on fake installs: backups listed newest first with the state their files would give, deploy backups read from the restoration folder, a rollback that backs up the current files first and can itself be rolled back, a rollback to a deploy backup, and the refusals (no id: INVALID_ARGUMENT; an unknown id, a path, another install's backup: BACKUP_NOT_FOUND; a changed backup file, an unreadable backup.json, a deploy backup without the helper or with a truncated, misnamed or non-.NET DLL: BACKUP_DAMAGED; the game running) that leave the game as it was. The .orig's hash is checked after every action.
// ROLE: Tests
// TALKS TO: launcher/Core/Actions/BackupActions.cs, launcher/Core/Actions/PatchActions.cs, launcher/Core/Connections/GameBackupConnection.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/BackupEntry.cs, launcher/Core/Shapes/BackupKind.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/PatchOperation.cs, launcher/Core/Shapes/PatchOperationResult.cs, launcher/Core/Shapes/PatchState.cs, launcher/Core/Shapes/PatchStatus.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Shapes/RepairArguments.cs, launcher/Core/Shapes/RollbackArguments.cs, launcher/Tests/Actions/FakePatcher.cs, launcher/Tests/Actions/GameFolderFixture.cs, launcher/Tests/Actions/PatchLifecycleCollection.cs

using EEH.Core.Actions;
using EEH.Core.Connections;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

[Collection(PatchLifecycleCollection.Name)]
public class BackupActionsTests
{
    private static readonly Func<string, bool> NotRunning = _ => false;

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

    private static IReadOnlyList<BackupEntry> List(GameFolderFixture game) => DataOf<IReadOnlyList<BackupEntry>>(BackupActions.ListBackups(game.Folder), BackupActions.BackupsKey);

    private static PatchOperationResult Operation(ActionResult result) => DataOf<PatchOperationResult>(result, PatchActions.OperationKey);

    private static ActionResult Rollback(GameFolderFixture game, string? id, Func<string, bool>? running = null) =>
        BackupActions.Rollback(new RollbackArguments(game.Folder, id), null, running ?? NotRunning);

    // A repair (backup R of the earlier build and the fixture helper), then a remove-patch (backup P of the fresh patch and the shipped helper).
    private static (string Repaired, string Removed) RepairThenRemove(GameFolderFixture game)
    {
        string repaired = Operation(PatchActions.Repair(new RepairArguments(game.Folder), null, NotRunning, FakePatcher.Clean)).Backup!.Id;
        string removed = Operation(PatchActions.RemovePatch(game.Folder, null, NotRunning)).Backup!.Id;
        return (repaired, removed);
    }

    private static void AssertOriginalKept(GameFolderFixture game, byte[] original)
    {
        Assert.Equal(GameFolderFixture.Hash(original), game.HashOfGameFile(GameFolderFixture.OriginalPath));
        Assert.Empty(Directory.GetFiles(game.GamePath("epic_Data/Managed"), "*.eeh-writing"));
    }

    [Fact]
    public void BackupsAreListedNewestFirstWithTheStateTheirFilesWouldGive()
    {
        (GameFolderFixture game, byte[] original) = FakePatcher.NewGame();
        using GameFolderFixture cleanup = game;
        (string repaired, string removed) = RepairThenRemove(game);

        IReadOnlyList<BackupEntry> backups = List(game);

        Assert.Equal([removed, repaired], backups.Select(entry => entry.Id));
        Assert.All(backups, entry => Assert.Equal(BackupKind.Launcher, entry.Kind));
        Assert.Equal(PatchOperation.RemovePatch, backups[0].Reason);
        Assert.Equal(PatchState.PatchedVerified, backups[0].AssemblyState);
        Assert.Equal(PatchOperation.Repair, backups[1].Reason);
        Assert.Equal(PatchState.Modified, backups[1].AssemblyState);
        Assert.Equal(GameBackupConnection.FolderOf(removed), backups[0].Folder);
        AssertOriginalKept(game, original);
    }

    [Fact]
    public void RollbackBacksUpFirstAndCanItselfBeRolledBack()
    {
        (GameFolderFixture game, byte[] original) = FakePatcher.NewGame();
        using GameFolderFixture cleanup = game;
        (string repaired, string removed) = RepairThenRemove(game);
        var progress = new List<string>();

        ActionResult result = BackupActions.Rollback(new RollbackArguments(game.Folder, removed), new SynchronousProgress(line => progress.Add(line.Step)), NotRunning);

        PatchOperationResult operation = Operation(result);
        Assert.True(operation.Changed);
        Assert.Equal(removed, operation.RolledBackTo);
        Assert.Equal(PatchOperation.Rollback, operation.Backup!.Reason);
        Assert.Equal(removed, operation.Backup.RolledBackTo);
        Assert.Equal(GameFolderFixture.Hash(FakePatcher.FreshOf(original)), game.HashOfGameFile(GameFolderFixture.LivePath));
        Assert.Equal(FakePatcher.ShippedHelperHash, game.HashOfGameFile(GameFolderFixture.HelperPath));
        Assert.Equal(PatchState.PatchedVerified, DataOf<PatchStatus>(result, PatchActions.PatchKey).State);
        Assert.Equal(["checking-backup", "backing-up", "writing", "verifying"], progress.Distinct());
        AssertOriginalKept(game, original);

        Operation(Rollback(game, repaired));

        Assert.Equal(GameFolderFixture.Hash(GameFolderFixture.EarlierBuild), game.HashOfGameFile(GameFolderFixture.LivePath));
        Assert.Equal(GameFolderFixture.Hash(GameFolderFixture.HelperBuild), game.HashOfGameFile(GameFolderFixture.HelperPath));

        Operation(Rollback(game, operation.Backup.Id));

        Assert.Equal(GameFolderFixture.Hash(original), game.HashOfGameFile(GameFolderFixture.LivePath));
        Assert.Null(game.HashOfGameFile(GameFolderFixture.HelperPath));
        Assert.Equal(5, List(game).Count);
        AssertOriginalKept(game, original);
    }

    [Fact]
    public void RollbackRefusesAnythingButAnIntactBackupOfThisInstall()
    {
        (GameFolderFixture game, byte[] original) = FakePatcher.NewGame();
        using GameFolderFixture cleanup = game;
        (GameFolderFixture other, byte[] _) = FakePatcher.NewGame();
        using GameFolderFixture otherCleanup = other;
        (string repaired, _) = RepairThenRemove(game);
        string foreign = Operation(PatchActions.RemovePatch(other.Folder, null, NotRunning)).Backup!.Id;
        IReadOnlyDictionary<string, string> before = game.Snapshot();

        AssertFailed(Rollback(game, "20000101_000000"), ErrorCode.BackupNotFound);
        AssertFailed(Rollback(game, null), ErrorCode.InvalidArgument);
        AssertFailed(Rollback(game, " "), ErrorCode.InvalidArgument);
        AssertFailed(Rollback(game, GameBackupConnection.FolderOf(repaired)), ErrorCode.BackupNotFound);
        AssertFailed(Rollback(game, "..\\" + repaired), ErrorCode.BackupNotFound);
        AssertFailed(Rollback(game, foreign), ErrorCode.BackupNotFound);
        AssertFailed(Rollback(game, repaired, _ => true), ErrorCode.GameRunning);
        File.WriteAllText(GameBackupConnection.FilePath(repaired, "Assembly-CSharp.dll"), "changed after the backup");
        ActionResult changed = Rollback(game, repaired);

        AssertFailed(changed, ErrorCode.BackupDamaged);
        Assert.Contains("no longer matches its record", changed.Error!.Message);
        Assert.Equal(before, game.Snapshot());
        AssertOriginalKept(game, original);
    }

    [Fact]
    public void ABackupWhoseRecordCannotBeReadIsListedAsUnreadableAndRefusedAsDamaged()
    {
        (GameFolderFixture game, byte[] original) = FakePatcher.NewGame();
        using GameFolderFixture cleanup = game;
        (string repaired, _) = RepairThenRemove(game);
        File.WriteAllText(Path.Combine(GameBackupConnection.FolderOf(repaired), "backup.json"), "{ not json");
        IReadOnlyDictionary<string, string> before = game.Snapshot();

        ActionResult listed = BackupActions.ListBackups(game.Folder);
        ActionResult refused = Rollback(game, repaired);

        Assert.DoesNotContain(repaired, DataOf<IReadOnlyList<BackupEntry>>(listed, BackupActions.BackupsKey).Select(entry => entry.Id));
        Assert.Contains(repaired, DataOf<IReadOnlyList<string>>(listed, BackupActions.UnreadableKey));
        AssertFailed(refused, ErrorCode.BackupDamaged);
        Assert.Contains("backup.json", refused.Error!.Message);
        Assert.Equal(before, game.Snapshot());
        AssertOriginalKept(game, original);
    }

    [Fact]
    public void ADeployBackupIsListedAndCanBeRolledBackToWithoutBeingChanged()
    {
        (GameFolderFixture game, byte[] original) = FakePatcher.NewGame(withRestoration: true);
        using GameFolderFixture cleanup = game;
        byte[] deployed = GameFolderFixture.AssemblyBuild("Assembly-CSharp", "Deployed");
        byte[] helper = GameFolderFixture.AssemblyBuild("EEHOffline", "Deployed");
        game.WriteDeployBackup("20261205_193835", deployed);
        File.WriteAllBytes(Path.Combine(game.Restoration, "backups", "live_20261205_193835", "EEHOffline.dll"), helper);
        game.WriteDeployBackup("20261204_100000", deployed);
        string restoration = game.Restoration;
        var deployBefore = Directory.GetFiles(restoration, "*", SearchOption.AllDirectories).ToDictionary(path => path, path => GameFolderFixture.Hash(File.ReadAllBytes(path)));

        IReadOnlyList<BackupEntry> backups = List(game);
        ActionResult refused = Rollback(game, "live_20261204_100000");
        PatchOperationResult operation = Operation(Rollback(game, "live_20261205_193835"));

        Assert.Equal(["live_20261205_193835", "live_20261204_100000"], backups.Select(entry => entry.Id));
        Assert.All(backups, entry => Assert.Equal(BackupKind.Deploy, entry.Kind));
        AssertFailed(refused, ErrorCode.BackupDamaged);
        Assert.Contains("EEHOffline.dll is missing", refused.Error!.Message);
        Assert.Equal("live_20261205_193835", operation.RolledBackTo);
        Assert.Equal(GameFolderFixture.Hash(deployed), game.HashOfGameFile(GameFolderFixture.LivePath));
        Assert.Equal(GameFolderFixture.Hash(helper), game.HashOfGameFile(GameFolderFixture.HelperPath));
        Assert.Equal(deployBefore, Directory.GetFiles(restoration, "*", SearchOption.AllDirectories).ToDictionary(path => path, path => GameFolderFixture.Hash(File.ReadAllBytes(path))));
        AssertOriginalKept(game, original);
    }

    [Theory]
    [InlineData("truncated")]
    [InlineData("misnamed")]
    [InlineData("text")]
    public void ADeployBackupWhoseFilesAreNotTheWholeAssembliesIsRefusedAsDamaged(string damage)
    {
        (GameFolderFixture game, byte[] original) = FakePatcher.NewGame(withRestoration: true);
        using GameFolderFixture cleanup = game;
        byte[] deployed = GameFolderFixture.AssemblyBuild("Assembly-CSharp", "Deployed");
        byte[] broken = damage switch
        {
            "truncated" => deployed[..(deployed.Length / 2)],
            "misnamed" => GameFolderFixture.AssemblyBuild("Assembly-CSharp-firstpass", "Deployed"),
            _ => GameFolderFixture.CurrentBuild,
        };
        game.WriteDeployBackup("20261205_193835", broken);
        File.WriteAllBytes(Path.Combine(game.Restoration, "backups", "live_20261205_193835", "EEHOffline.dll"), GameFolderFixture.AssemblyBuild("EEHOffline", "Deployed"));
        IReadOnlyDictionary<string, string> before = game.Snapshot();

        ActionResult refused = Rollback(game, "live_20261205_193835");

        AssertFailed(refused, ErrorCode.BackupDamaged);
        Assert.Contains("not a readable .NET assembly named Assembly-CSharp", refused.Error!.Message);
        Assert.Equal(before, game.Snapshot());
        AssertOriginalKept(game, original);
    }

    // Reports each line at once, on the caller's thread.
    private sealed class SynchronousProgress(Action<ProgressLine> report) : IProgress<ProgressLine>
    {
        public void Report(ProgressLine value) => report(value);
    }
}
