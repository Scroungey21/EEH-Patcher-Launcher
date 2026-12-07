// FILE: launcher/Tests/Actions/SavesActionsTests.cs
// WHAT: Tests the Saves actions on scratch saves: Back up now, Reset (the key and eeh_local.db really gone, Logs kept) and a restore of its before_reset backup give the starting save back byte for byte; the harness export layout (had_key.txt the byte "1" or "0", no backup.json, no Logs) restores identically; the argument and source refusals; a damaged backup is refused; a backup damaged before its read-back fails with SAVE_BACKUP_FAILED and nothing deleted; GAME_RUNNING, OPERATION_IN_PROGRESS (either lock) and SAVE_LOCATION_INVALID change nothing; pruning keeps backupsToKeep; the profile store is adopted on first use.
// ROLE: Tests
// TALKS TO: launcher/Core/Actions/SavesActions.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/SessionConnection.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/LauncherSettings.cs, launcher/Core/Shapes/ProfileEntry.cs, launcher/Core/Shapes/SaveBackupArguments.cs, launcher/Core/Shapes/SaveBackupEntry.cs, launcher/Core/Shapes/SaveBackupReason.cs, launcher/Core/Shapes/SaveFingerprint.cs, launcher/Core/Shapes/SaveListArguments.cs, launcher/Core/Shapes/SaveLocation.cs, launcher/Core/Shapes/SaveOperationResult.cs, launcher/Core/Shapes/SaveResetArguments.cs, launcher/Core/Shapes/SaveRestoreArguments.cs, launcher/Tests/Actions/SavesCollection.cs, launcher/Tests/Actions/ScratchSaveFixture.cs, launcher/Tests/TestDataFolder.cs, launcher/Tests/TestSaveLocation.cs

using EEH.Core.Actions;
using EEH.Core.Connections;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

[Collection(SavesCollection.Name)]
public class SavesActionsTests
{
    private static readonly Func<bool> NotRunning = () => false;
    private static readonly Func<bool> Running = () => true;

    private static SaveOperationResult Operation(ActionResult result)
    {
        Assert.True(result.Ok, result.Error?.Code + ": " + result.Error?.Message);
        return (SaveOperationResult)result.Data![SavesActions.OperationKey]!;
    }

    private static void AssertRefused(ErrorCode code, ActionResult result)
    {
        Assert.False(result.Ok);
        Assert.Equal(code, result.Error!.Code);
    }

    private static IReadOnlyList<SaveBackupEntry> Backups()
    {
        ActionResult listed = SavesActions.ListBackups(new SaveListArguments());
        Assert.True(listed.Ok);
        return (IReadOnlyList<SaveBackupEntry>)listed.Data![SavesActions.BackupsKey]!;
    }

    private static string NewFolder() => Path.Combine(TestSaveLocation.RunFolder, "export-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void ResetThenRestoreGivesTheSameSaveBack()
    {
        using var save = new ScratchSaveFixture("reset-restore");
        save.SeedFixture();
        string start = save.State();
        SaveOperationResult manual = Operation(SavesActions.BackUp(new SaveBackupArguments(), null, save.Location, NotRunning));
        Assert.Equal(SaveBackupReason.Manual, manual.Backup!.Reason);
        SaveOperationResult reset = Operation(SavesActions.Reset(new SaveResetArguments(), null, save.Location, NotRunning));
        Assert.False(save.KeyExists());
        Assert.False(File.Exists(save.DatabasePath));
        Assert.True(File.Exists(Path.Combine(save.Folder, "Logs", "Log#12-06-2026.txt")));
        Assert.False(reset.After.HadKey);
        Assert.Equal(SaveBackupReason.BeforeReset, reset.Backup!.Reason);
        SaveOperationResult restored = Operation(SavesActions.Restore(new SaveRestoreArguments(Backup: reset.Backup.Id), null, save.Location, NotRunning));
        Assert.Equal(start, save.State());
        Assert.Equal(SaveBackupReason.BeforeRestore, restored.Backup!.Reason);
        Assert.False(restored.Backup.Fingerprint!.HadKey);
        Assert.Equal(959, restored.After.ValueCount);
        Assert.False(SessionConnection.SentinelExists());
        Assert.Equal(3, Backups().Count);
    }

    [Fact]
    public void TheExportLayoutIsSaveGuardsAndRestoresIdentically()
    {
        using var save = new ScratchSaveFixture("export");
        save.SeedSynthetic(1);
        string start = save.State();
        string folder = NewFolder();
        SaveOperationResult exported = Operation(SavesActions.BackUp(new SaveBackupArguments(folder), null, save.Location, NotRunning));
        Assert.Equal(folder, exported.ExportedTo);
        Assert.Null(exported.Backup);
        Assert.Equal([(byte)'1'], File.ReadAllBytes(Path.Combine(folder, "had_key.txt")));
        Assert.False(File.Exists(Path.Combine(folder, "backup.json")));
        Assert.True(File.Exists(Path.Combine(folder, "save_registry.reg")));
        Assert.True(File.Exists(Path.Combine(folder, "persistent", "eeh_local.db")));
        Assert.False(Directory.Exists(Path.Combine(folder, "persistent", "Logs")));
        Assert.Empty(Backups());
        save.SeedSynthetic(2);
        Assert.NotEqual(start, save.State());
        Operation(SavesActions.Restore(new SaveRestoreArguments(Folder: folder), null, save.Location, NotRunning));
        Assert.Equal(start, save.State());
        AssertRefused(ErrorCode.InvalidArgument, SavesActions.BackUp(new SaveBackupArguments(folder), null, save.Location, NotRunning));
    }

    [Fact]
    public void AFirstLaunchExportsAsHadKeyZero()
    {
        using var save = new ScratchSaveFixture("export-empty");
        string folder = NewFolder();
        SaveOperationResult exported = Operation(SavesActions.BackUp(new SaveBackupArguments(folder), null, save.Location, NotRunning));
        Assert.False(exported.After.HadKey);
        Assert.Equal([(byte)'0'], File.ReadAllBytes(Path.Combine(folder, "had_key.txt")));
        Assert.False(File.Exists(Path.Combine(folder, "save_registry.reg")));
    }

    [Fact]
    public void ResetWithAFolderExportsTheSaveFirst()
    {
        using var save = new ScratchSaveFixture("reset-folder");
        save.SeedSynthetic(4);
        string start = save.State();
        string folder = NewFolder();
        Assert.Equal(folder, Operation(SavesActions.Reset(new SaveResetArguments(folder), null, save.Location, NotRunning)).ExportedTo);
        Assert.False(save.KeyExists());
        Operation(SavesActions.Restore(new SaveRestoreArguments(Folder: folder), null, save.Location, NotRunning));
        Assert.Equal(start, save.State());
    }

    [Fact]
    public void BadRestoreArgumentsAndSourcesAreRefused()
    {
        using var save = new ScratchSaveFixture("restore-refused");
        save.SeedSynthetic(1);
        string start = save.State();
        string empty = NewFolder();
        Directory.CreateDirectory(empty);
        AssertRefused(ErrorCode.InvalidArgument, SavesActions.Restore(new SaveRestoreArguments(), null, save.Location, NotRunning));
        AssertRefused(ErrorCode.InvalidArgument, SavesActions.Restore(new SaveRestoreArguments("20261206_100000", empty), null, save.Location, NotRunning));
        AssertRefused(ErrorCode.BackupNotFound, SavesActions.Restore(new SaveRestoreArguments(Backup: "20200101_000000"), null, save.Location, NotRunning));
        AssertRefused(ErrorCode.BackupNotFound, SavesActions.Restore(new SaveRestoreArguments(Backup: @"..\..\x"), null, save.Location, NotRunning));
        AssertRefused(ErrorCode.SaveNotFound, SavesActions.Restore(new SaveRestoreArguments(Folder: empty), null, save.Location, NotRunning));
        Assert.Equal(start, save.State());
    }

    [Fact]
    public void ADamagedBackupIsNotRestored()
    {
        using var save = new ScratchSaveFixture("damaged");
        save.SeedSynthetic(1);
        SaveOperationResult manual = Operation(SavesActions.BackUp(new SaveBackupArguments(), null, save.Location, NotRunning));
        File.AppendAllText(Path.Combine(manual.Backup!.Folder, "persistent", "eeh_local.db"), "changed");
        save.SeedSynthetic(2);
        string start = save.State();
        Assert.False(Backups().Single().Intact);
        AssertRefused(ErrorCode.BackupDamaged, SavesActions.Restore(new SaveRestoreArguments(Backup: manual.Backup.Id), null, save.Location, NotRunning));
        Assert.Equal(start, save.State());
    }

    [Fact]
    public void ABackupDamagedBeforeItsCheckStopsTheResetWithNothingDeleted()
    {
        using var save = new ScratchSaveFixture("backup-check");
        save.SeedSynthetic(5);
        string start = save.State();
        var hooks = new SavesActions.SaveTestHooks(BeforeBackupCheck: folder => File.AppendAllText(Path.Combine(folder, "save_registry.reg"), "x"));
        AssertRefused(ErrorCode.SaveBackupFailed, SavesActions.Reset(new SaveResetArguments(), null, save.Location, NotRunning, hooks));
        Assert.Equal(start, save.State());
        Assert.True(save.KeyExists());
        Assert.False(SessionConnection.SentinelExists());
        Assert.Empty(Backups());
    }

    [Fact]
    public void ARunningGameChangesNothing()
    {
        using var save = new ScratchSaveFixture("game-running");
        save.SeedSynthetic(1);
        string folder = NewFolder();
        Operation(SavesActions.BackUp(new SaveBackupArguments(folder), null, save.Location, NotRunning));
        save.SeedSynthetic(2);
        string start = save.State();
        AssertRefused(ErrorCode.GameRunning, SavesActions.BackUp(new SaveBackupArguments(), null, save.Location, Running));
        AssertRefused(ErrorCode.GameRunning, SavesActions.Reset(new SaveResetArguments(), null, save.Location, Running));
        AssertRefused(ErrorCode.GameRunning, SavesActions.Restore(new SaveRestoreArguments(Folder: folder), null, save.Location, Running));
        Assert.Equal(start, save.State());
        Assert.Empty(Backups());
    }

    [Fact]
    public void AHeldLockMeansOperationInProgress()
    {
        using var save = new ScratchSaveFixture("locked");
        save.SeedSynthetic(1);
        string start = save.State();
        using (IDisposable? held = SessionConnection.LockSession())
        {
            Assert.NotNull(held);
            AssertRefused(ErrorCode.OperationInProgress, SavesActions.Reset(new SaveResetArguments(), null, save.Location, NotRunning));
        }
        using (IDisposable? held = SessionConnection.LockSave(save.Location.Key, save.Location.PersistentFolder))
        {
            Assert.NotNull(held);
            AssertRefused(ErrorCode.OperationInProgress, SavesActions.BackUp(new SaveBackupArguments(), null, save.Location, NotRunning));
        }
        Assert.Equal(start, save.State());
        Operation(SavesActions.BackUp(new SaveBackupArguments(), null, save.Location, NotRunning));
    }

    [Fact]
    public void AnUnsafeLocationIsRefused()
    {
        ScratchSaveFixture.CleanDataFolder();
        string folder = Path.Combine(TestSaveLocation.RunFolder, "never", "LocalLow");
        var outsideKey = new SaveLocation(@"HKLM\Software\EEHRestorationTest\never", folder, true, true);
        var insideData = new SaveLocation(TestSaveLocation.RunKey + @"\never", Path.Combine(TestDataFolder.Folder, "LocalLow"), true, true);
        AssertRefused(ErrorCode.SaveLocationInvalid, SavesActions.Reset(new SaveResetArguments(), null, outsideKey, NotRunning));
        AssertRefused(ErrorCode.SaveLocationInvalid, SavesActions.BackUp(new SaveBackupArguments(), null, insideData, NotRunning));
        AssertRefused(ErrorCode.SaveLocationInvalid, SavesActions.GetState(outsideKey));
        Assert.False(Directory.Exists(folder));
    }

    [Fact]
    public void PruningKeepsBackupsToKeep()
    {
        using var save = new ScratchSaveFixture("prune");
        save.SeedSynthetic(1);
        Assert.True(DataFolderConnection.WriteSettings(new LauncherSettings(BackupsToKeep: 2)));
        var ids = new List<string>();
        for (int count = 0; count < 4; count++)
        {
            ids.Add(Operation(SavesActions.BackUp(new SaveBackupArguments(), null, save.Location, NotRunning)).Backup!.Id);
        }
        Assert.Equal([ids[3], ids[2]], Backups().Select(backup => backup.Id));
    }

    [Fact]
    public void TheFirstUseAdoptsTheSaveAsMain()
    {
        using var save = new ScratchSaveFixture("adopt");
        save.SeedSynthetic(1);
        ActionResult state = SavesActions.GetState(save.Location);
        Assert.True(state.Ok);
        var profile = (ProfileEntry)state.Data![SavesActions.ActiveProfileKey]!;
        Assert.Equal("Main", profile.Name);
        Assert.True(profile.Active);
        Assert.True(((SaveFingerprint)state.Data[SavesActions.LiveKey]!).HadKey);
        AssertRefused(ErrorCode.ProfileNotFound, SavesActions.ListBackups(new SaveListArguments("profile-20200101-000000")));
    }
}
