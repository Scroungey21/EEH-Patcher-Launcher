// FILE: launcher/Tests/Actions/FlagsLifecycleTests.cs
// WHAT: Tests what the patch operations do with the switch file eeh_flags.json (Phase 5: Play writes it and leaves it, remove-patch deletes it) on fake installs with the fake patcher: remove-patch deletes it once its own two-file write succeeded (its bytes kept in backups\flags), a refused remove-patch and one whose two-file write fails leave it, a switch file held open leaves remove-patch ok with a warning, and rollback and repair leave it as it is.
// ROLE: Tests
// TALKS TO: launcher/Core/Actions/BackupActions.cs, launcher/Core/Actions/PatchActions.cs, launcher/Core/Connections/FlagFileConnection.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/PatchOperationResult.cs, launcher/Core/Shapes/RepairArguments.cs, launcher/Core/Shapes/RollbackArguments.cs, launcher/Tests/Actions/FakePatcher.cs, launcher/Tests/Actions/GameFolderFixture.cs, launcher/Tests/Actions/PatchLifecycleCollection.cs

using EEH.Core.Actions;
using EEH.Core.Connections;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

[Collection(PatchLifecycleCollection.Name)]
public class FlagsLifecycleTests
{
    private static readonly Func<string, bool> NotRunning = _ => false;
    private static readonly byte[] SwitchFile = "{\n  \"Patch_HeroType_IsAvailable_UnlockAll\": false\n}\n"u8.ToArray();

    private static PatchOperationResult Operation(ActionResult result)
    {
        Assert.True(result.Ok, result.Error?.Code + ": " + result.Error?.Message);
        return (PatchOperationResult)result.Data![PatchActions.OperationKey]!;
    }

    private static string Repair(GameFolderFixture game) => Operation(PatchActions.Repair(new RepairArguments(game.Folder), null, NotRunning, FakePatcher.Clean)).Backup!.Id;

    private static IReadOnlyList<string> KeptCopies() =>
        Directory.Exists(FlagFileConnection.BackupFolder) ? Directory.GetFiles(FlagFileConnection.BackupFolder, "*.json").Order(StringComparer.Ordinal).ToList() : [];

    [Fact]
    public void RemovePatchDeletesTheSwitchFileAfterItsWriteAndKeepsACopy()
    {
        (GameFolderFixture game, _) = FakePatcher.NewGame();
        using GameFolderFixture cleanup = game;
        Repair(game);
        game.WriteGameFile(FlagFileConnection.FileName, SwitchFile);
        IReadOnlyList<string> before = KeptCopies();

        PatchOperationResult removed = Operation(PatchActions.RemovePatch(game.Folder, null, NotRunning));

        Assert.True(removed.Changed);
        Assert.False(File.Exists(FlagFileConnection.PathOf(game.Folder)));
        string copy = Assert.Single(KeptCopies().Except(before));
        Assert.Equal(SwitchFile, File.ReadAllBytes(copy));
        // Already original: still ok, and nothing is left to delete.
        Operation(PatchActions.RemovePatch(game.Folder, null, NotRunning));
        Assert.False(File.Exists(FlagFileConnection.PathOf(game.Folder)));
    }

    [Fact]
    public void ARefusedRemovePatchLeavesTheSwitchFile()
    {
        (GameFolderFixture game, _) = FakePatcher.NewGame();
        using GameFolderFixture cleanup = game;
        Repair(game);
        game.WriteGameFile(FlagFileConnection.FileName, SwitchFile);

        ActionResult refused = PatchActions.RemovePatch(game.Folder, null, _ => true);

        Assert.Equal(ErrorCode.GameRunning, refused.Error!.Code);
        Assert.Equal(SwitchFile, File.ReadAllBytes(FlagFileConnection.PathOf(game.Folder)));
    }

    // The two-file write fails (the helper held open, so it cannot be removed): the files are put back and the switch file is not touched.
    [Fact]
    public void AFailedRemovePatchWriteLeavesTheSwitchFile()
    {
        (GameFolderFixture game, _) = FakePatcher.NewGame();
        using GameFolderFixture cleanup = game;
        Repair(game);
        game.WriteGameFile(FlagFileConnection.FileName, SwitchFile);
        IReadOnlyList<string> before = KeptCopies();
        ActionResult failed;

        using (new FileStream(game.GamePath(GameFolderFixture.HelperPath), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            failed = PatchActions.RemovePatch(game.Folder, null, NotRunning);
        }

        Assert.Equal(ErrorCode.GameWriteFailed, failed.Error!.Code);
        Assert.Equal(SwitchFile, File.ReadAllBytes(FlagFileConnection.PathOf(game.Folder)));
        Assert.Equal(before, KeptCopies());
    }

    // The game files are already the original when the switch file cannot be deleted (another program holds it): remove-patch stays ok, its data
    // carries a warning naming the file, and the file is still there for a later remove-patch.
    [Fact]
    public void ASwitchFileHeldOpenLeavesRemovePatchOkWithAWarning()
    {
        (GameFolderFixture game, _) = FakePatcher.NewGame();
        using GameFolderFixture cleanup = game;
        Repair(game);
        game.WriteGameFile(FlagFileConnection.FileName, SwitchFile);
        ActionResult removed;

        using (new FileStream(FlagFileConnection.PathOf(game.Folder), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            removed = PatchActions.RemovePatch(game.Folder, null, NotRunning);
        }

        Assert.True(Operation(removed).Changed);
        string warning = Assert.IsType<string>(removed.Data![PatchActions.WarningKey]);
        Assert.Contains(FlagFileConnection.PathOf(game.Folder), warning);
        Assert.Equal(SwitchFile, File.ReadAllBytes(FlagFileConnection.PathOf(game.Folder)));
        ActionResult again = PatchActions.RemovePatch(game.Folder, null, NotRunning);
        Operation(again);
        Assert.False(again.Data!.ContainsKey(PatchActions.WarningKey));
        Assert.False(File.Exists(FlagFileConnection.PathOf(game.Folder)));
    }

    [Fact]
    public void RollbackAndRepairLeaveTheSwitchFile()
    {
        (GameFolderFixture game, _) = FakePatcher.NewGame();
        using GameFolderFixture cleanup = game;
        Repair(game);
        string removed = Operation(PatchActions.RemovePatch(game.Folder, null, NotRunning)).Backup!.Id;
        game.WriteGameFile(FlagFileConnection.FileName, SwitchFile);

        Operation(BackupActions.Rollback(new RollbackArguments(game.Folder, removed), null, NotRunning));
        Assert.Equal(SwitchFile, File.ReadAllBytes(FlagFileConnection.PathOf(game.Folder)));

        Operation(PatchActions.Repair(new RepairArguments(game.Folder), null, NotRunning, FakePatcher.Clean));
        Assert.Equal(SwitchFile, File.ReadAllBytes(FlagFileConnection.PathOf(game.Folder)));
    }
}
