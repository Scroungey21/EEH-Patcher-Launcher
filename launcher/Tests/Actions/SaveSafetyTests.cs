// FILE: launcher/Tests/Actions/SaveSafetyTests.cs
// WHAT: Tests the save safety fixes of the Phase 3 fix stage on scratch saves: a live save that reg.exe could not import back is never backed up (SAVE_BACKUP_FAILED, nothing written); a profile whose stored slot is damaged cannot be deleted or duplicated (BACKUP_DAMAGED); a backup or a left sentinel from another save location is never written into this one; and every stored export of the real save in this checkout passes the import check.
// ROLE: Tests
// TALKS TO: launcher/Core/Actions/SavesActions.cs, launcher/Core/Actions/ProfilesActions.cs, launcher/Core/Connections/ProfileStoreConnection.cs, launcher/Core/Connections/SaveRegistryConnection.cs, launcher/Core/Connections/SessionConnection.cs, launcher/Core/Rules/SaveRules.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/SessionSentinel.cs, launcher/Tests/Actions/SavesCollection.cs, launcher/Tests/Actions/ScratchSaveFixture.cs, launcher/Tests/TestSaveLocation.cs, launcher/Core/Shapes/ProfileArguments.cs, launcher/Core/Shapes/ProfileEntry.cs, launcher/Core/Shapes/ProfileNameArguments.cs, launcher/Core/Shapes/RecoverArguments.cs, launcher/Core/Shapes/RecoveryChoice.cs, launcher/Core/Shapes/SaveBackupArguments.cs, launcher/Core/Shapes/SaveBackupEntry.cs, launcher/Core/Shapes/SaveListArguments.cs, launcher/Core/Shapes/SaveLocation.cs, launcher/Core/Shapes/SaveOperation.cs, launcher/Core/Shapes/SaveOperationResult.cs, launcher/Core/Shapes/SaveResetArguments.cs, launcher/Core/Shapes/SaveRestoreArguments.cs, launcher/Core/Shapes/SessionKind.cs

using EEH.Core.Actions;
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

[Collection(SavesCollection.Name)]
public class SaveSafetyTests
{
    private static readonly Func<bool> NotRunning = () => false;

    private static ActionResult Ok(ActionResult result)
    {
        Assert.True(result.Ok, result.Error?.Code + ": " + result.Error?.Message);
        return result;
    }

    private static void AssertRefused(ErrorCode code, ActionResult result)
    {
        Assert.False(result.Ok, "expected " + code);
        Assert.Equal(code, result.Error!.Code);
    }

    private static string ActiveId() => (string)Ok(ProfilesActions.List()).Data![ProfilesActions.ActiveProfileKey]!;

    private static IReadOnlyList<SaveBackupEntry> Backups() => (IReadOnlyList<SaveBackupEntry>)Ok(SavesActions.ListBackups(new SaveListArguments())).Data![SavesActions.BackupsKey]!;

    private static SaveOperationResult BackUp(ScratchSaveFixture save) =>
        (SaveOperationResult)Ok(SavesActions.BackUp(new SaveBackupArguments(), null, save.Location, NotRunning)).Data![SavesActions.OperationKey]!;

    [Fact]
    public void ASaveThatCannotBeImportedBackIsNeverBackedUp()
    {
        using var save = new ScratchSaveFixture("multiline-backup");
        save.SeedSynthetic(1);
        save.SetString("note", "first line\r\nsecond line");
        string start = save.State();
        ActionResult refused = SavesActions.BackUp(new SaveBackupArguments(), null, save.Location, NotRunning);
        AssertRefused(ErrorCode.SaveBackupFailed, refused);
        Assert.Contains("line break", refused.Error!.Message);
        Assert.Empty(Backups());
        AssertRefused(ErrorCode.SaveBackupFailed, SavesActions.Reset(new SaveResetArguments(), null, save.Location, NotRunning));
        Assert.Equal(start, save.State());
    }

    [Fact]
    public void AProfileWithADamagedSlotIsNeitherDeletedNorDuplicated()
    {
        using var save = new ScratchSaveFixture("damaged-slot");
        save.SeedSynthetic(1);
        string main = ActiveId();
        string second = ((ProfileEntry)Ok(ProfilesActions.Create(new ProfileNameArguments(Name: "Second"), null, save.Location, NotRunning)).Data![ProfilesActions.ProfileKey]!).Id;
        Ok(ProfilesActions.Switch(new ProfileArguments(second), null, save.Location, NotRunning));
        File.AppendAllText(Path.Combine(ProfileStoreConnection.SlotFolder(main), "persistent", "eeh_local.db"), "changed after it was stored");
        AssertRefused(ErrorCode.BackupDamaged, ProfilesActions.Delete(new ProfileArguments(main), null, save.Location, NotRunning));
        AssertRefused(ErrorCode.BackupDamaged, ProfilesActions.Duplicate(new ProfileNameArguments(main, "Copy"), null, save.Location, NotRunning));
        IReadOnlyList<ProfileEntry> profiles = (IReadOnlyList<ProfileEntry>)Ok(ProfilesActions.List()).Data![ProfilesActions.ProfilesKey]!;
        Assert.Equal(2, profiles.Count);
        Assert.True(ProfileStoreConnection.HasSlot(main));
    }

    [Fact]
    public void ABackupFromAnotherSaveLocationIsNeverRestoredHere()
    {
        using var save = new ScratchSaveFixture("location-a");
        save.SeedSynthetic(1);
        string id = BackUp(save).Backup!.Id;
        SaveLocation other = TestSaveLocation.Unique("location-b");
        ActionResult refused = SavesActions.Restore(new SaveRestoreArguments(Backup: id), null, other, NotRunning);
        AssertRefused(ErrorCode.BackupDamaged, refused);
        Assert.Contains("taken from the save key", refused.Error!.Message);
        Assert.Equal(1, ScratchSaveFixture.Reg("query", other.Key));
        Ok(SavesActions.Restore(new SaveRestoreArguments(Backup: id), null, save.Location, NotRunning));
    }

    [Fact]
    public void ALeftSentinelFromAnotherSaveLocationIsNotRestoredHere()
    {
        using var save = new ScratchSaveFixture("sentinel-a");
        save.SeedSynthetic(1);
        SaveBackupEntry backup = BackUp(save).Backup!;
        string start = save.State();
        var sentinel = new SessionSentinel(SessionKind.Operation, SaveOperation.SaveRestore, ActiveId(), null, backup.Id, backup.Folder, SaveRules.WritingSave,
            DateTimeOffset.UtcNow, Environment.ProcessId, save.Location.Key, save.Location.PersistentFolder);
        Assert.True(SessionConnection.WriteSentinel(sentinel));
        SaveLocation other = TestSaveLocation.Unique("sentinel-b");
        ActionResult refused = SavesActions.Recover(new RecoverArguments(RecoveryChoice.Restore), null, other, NotRunning);
        AssertRefused(ErrorCode.SaveLocationInvalid, refused);
        Assert.True(SessionConnection.SentinelExists());
        Assert.Equal(1, ScratchSaveFixture.Reg("query", other.Key));
        Ok(SavesActions.Recover(new RecoverArguments(RecoveryChoice.Keep), null, save.Location, NotRunning));
        Assert.False(SessionConnection.SentinelExists());
        Assert.Equal(start, save.State());
    }

    // Every export of the real save kept in restoration\ (the fixture, the runs, the baseline) must pass the import check, or the stricter check would
    // refuse a real backup; so must a fresh read-only export named by EEH_TEST_EXTRA_REG when set. Skipped when this checkout has none.
    [Fact]
    public void EveryStoredExportOfTheRealSavePassesTheImportCheck()
    {
        string? fixture = ScratchSaveFixture.FixtureFolder();
        Assert.SkipUnless(fixture is not null, "restoration/fixtures/returning_l14 is not in this checkout");
        string restoration = Path.GetFullPath(Path.Combine(fixture!, "..", ".."));
        string? extra = Environment.GetEnvironmentVariable("EEH_TEST_EXTRA_REG");
        string[] files = [.. Directory.GetFiles(restoration, "save_registry.reg", SearchOption.AllDirectories), .. extra is null ? [] : new[] { extra }];
        Assert.NotEmpty(files);
        foreach (string file in files)
        {
            Assert.True(SaveRules.RegistryProblem(SaveRegistryConnection.ReadText(file)!) is null, file);
        }
    }
}
