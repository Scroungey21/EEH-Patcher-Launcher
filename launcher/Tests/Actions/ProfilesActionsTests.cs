// FILE: launcher/Tests/Actions/ProfilesActionsTests.cs
// WHAT: Tests the Profiles actions on scratch saves: create (a first launch, not active, name checks), rename, duplicate of the active profile (its save copied), switch A to a new B (a first launch) and back to A byte for byte, B's own save kept through a second round trip (and its slot moved to backups as switched_to), the switch and delete refusals (PROFILE_NOT_FOUND, PROFILE_ACTIVE, GAME_RUNNING), delete with a final backup, restore-deleted (same id and name, its save back) and purge; the failure paths: a final backup damaged before its check keeps the profile and its slot, a switch failing inside the sentinel puts the save back (checked, sentinel gone, the old profile still active), and a broken store (every profile with a slot, active.json naming none) still has an active profile that delete refuses.
// ROLE: Tests
// TALKS TO: launcher/Core/Actions/ProfilesActions.cs, launcher/Core/Actions/SavesActions.cs, launcher/Core/Connections/ProfileStoreConnection.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/DeletedProfileArguments.cs, launcher/Core/Shapes/DeletedProfileEntry.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/ProfileArguments.cs, launcher/Core/Shapes/ProfileEntry.cs, launcher/Core/Shapes/ProfileNameArguments.cs, launcher/Core/Shapes/SaveBackupEntry.cs, launcher/Core/Shapes/SaveBackupReason.cs, launcher/Core/Shapes/SaveListArguments.cs, launcher/Tests/Actions/SavesCollection.cs, launcher/Tests/Actions/ScratchSaveFixture.cs, launcher/Core/Connections/SaveBackupConnection.cs, launcher/Core/Connections/SaveFolderConnection.cs, launcher/Core/Connections/SessionConnection.cs, launcher/Core/Shapes/ActiveProfileRecord.cs, launcher/Core/Shapes/SaveBackupArguments.cs, launcher/Core/Shapes/SaveOperationResult.cs

using EEH.Core.Actions;
using EEH.Core.Connections;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

[Collection(SavesCollection.Name)]
public class ProfilesActionsTests
{
    private static readonly Func<bool> NotRunning = () => false;
    private static readonly Func<bool> Running = () => true;

    private static ActionResult Ok(ActionResult result)
    {
        Assert.True(result.Ok, result.Error?.Code + ": " + result.Error?.Message);
        return result;
    }

    private static ProfileEntry Entry(ActionResult result) => (ProfileEntry)Ok(result).Data![ProfilesActions.ProfileKey]!;

    private static ProfileEntry Create(ScratchSaveFixture save, string? name) =>
        Entry(ProfilesActions.Create(new ProfileNameArguments(Name: name), null, save.Location, NotRunning));

    private static void Switch(ScratchSaveFixture save, string id) => Ok(ProfilesActions.Switch(new ProfileArguments(id), null, save.Location, NotRunning));

    private static IReadOnlyList<ProfileEntry> Profiles() => (IReadOnlyList<ProfileEntry>)Ok(ProfilesActions.List()).Data![ProfilesActions.ProfilesKey]!;

    private static IReadOnlyList<DeletedProfileEntry> Deleted() => (IReadOnlyList<DeletedProfileEntry>)Ok(ProfilesActions.List()).Data![ProfilesActions.DeletedKey]!;

    private static string ActiveId() => (string)Ok(ProfilesActions.List()).Data![ProfilesActions.ActiveProfileKey]!;

    private static void AssertRefused(ErrorCode code, ActionResult result)
    {
        Assert.False(result.Ok);
        Assert.Equal(code, result.Error!.Code);
    }

    [Fact]
    public void ANewProfileIsAFirstLaunchAndNotActive()
    {
        using var save = new ScratchSaveFixture("create");
        save.SeedSynthetic(1);
        string start = save.State();
        ProfileEntry second = Create(save, null);
        Assert.Equal("Profile 2", second.Name);
        Assert.False(second.Active);
        Assert.False(second.HasStoredSave);
        Assert.Equal(2, Profiles().Count);
        Assert.Equal("Main", Profiles().Single(profile => profile.Active).Name);
        AssertRefused(ErrorCode.ProfileNameTaken, ProfilesActions.Create(new ProfileNameArguments(Name: "main"), null, save.Location, NotRunning));
        AssertRefused(ErrorCode.ProfileNameInvalid, ProfilesActions.Create(new ProfileNameArguments(Name: " "), null, save.Location, NotRunning));
        AssertRefused(ErrorCode.InvalidArgument, ProfilesActions.Create(new ProfileNameArguments(second.Id, "x"), null, save.Location, NotRunning));
        Assert.Equal("Renamed", Entry(ProfilesActions.Rename(new ProfileNameArguments(second.Id, " Renamed "), null, save.Location, NotRunning)).Name);
        AssertRefused(ErrorCode.ProfileNameTaken, ProfilesActions.Rename(new ProfileNameArguments(second.Id, "MAIN"), null, save.Location, NotRunning));
        AssertRefused(ErrorCode.ProfileNotFound, ProfilesActions.Rename(new ProfileNameArguments("profile-20200101-000000", "x"), null, save.Location, NotRunning));
        Assert.Equal(start, save.State());
    }

    [Fact]
    public void SwitchingToANewProfileAndBackIsIdentical()
    {
        using var save = new ScratchSaveFixture("switch");
        save.SeedFixture();
        string start = save.State();
        string main = ActiveId();
        string second = Create(save, "Second").Id;
        Switch(save, second);
        Assert.False(save.KeyExists());
        Assert.False(File.Exists(save.DatabasePath));
        Assert.Equal(second, ActiveId());
        Assert.True(Profiles().Single(profile => profile.Id == main).HasStoredSave);
        save.SeedSynthetic(9);
        string secondSave = save.State();
        Switch(save, main);
        Assert.Equal(start, save.State());
        Assert.False(ProfileStoreConnection.HasSlot(main));
        Assert.True(ProfileStoreConnection.HasSlot(second));
        Switch(save, second);
        Assert.Equal(secondSave, save.State());
        Switch(save, main);
        Assert.Equal(start, save.State());
        IReadOnlyList<SaveBackupEntry> backups = (IReadOnlyList<SaveBackupEntry>)Ok(SavesActions.ListBackups(new SaveListArguments(main))).Data![SavesActions.BackupsKey]!;
        Assert.Contains(backups, backup => backup.Reason == SaveBackupReason.SwitchedTo && backup.Intact);
        Assert.Contains(backups, backup => backup.Reason == SaveBackupReason.BeforeSwitch && backup.Intact);
    }

    [Fact]
    public void SwitchRefusalsChangeNothing()
    {
        using var save = new ScratchSaveFixture("switch-refused");
        save.SeedSynthetic(1);
        string start = save.State();
        string main = ActiveId();
        string second = Create(save, "Second").Id;
        AssertRefused(ErrorCode.InvalidArgument, ProfilesActions.Switch(new ProfileArguments(), null, save.Location, NotRunning));
        AssertRefused(ErrorCode.ProfileNotFound, ProfilesActions.Switch(new ProfileArguments("profile-20200101-000000"), null, save.Location, NotRunning));
        AssertRefused(ErrorCode.ProfileNotFound, ProfilesActions.Switch(new ProfileArguments(@"..\profiles"), null, save.Location, NotRunning));
        AssertRefused(ErrorCode.ProfileActive, ProfilesActions.Switch(new ProfileArguments(main), null, save.Location, NotRunning));
        AssertRefused(ErrorCode.GameRunning, ProfilesActions.Switch(new ProfileArguments(second), null, save.Location, Running));
        Assert.Equal(start, save.State());
        Assert.Equal(main, ActiveId());
    }

    [Fact]
    public void DuplicatingTheActiveProfileCopiesTheLiveSave()
    {
        using var save = new ScratchSaveFixture("duplicate");
        save.SeedSynthetic(2);
        string start = save.State();
        ProfileEntry copy = Entry(ProfilesActions.Duplicate(new ProfileNameArguments(ActiveId()), null, save.Location, NotRunning));
        Assert.Equal("Main (2)", copy.Name);
        Assert.True(copy.HasStoredSave);
        AssertRefused(ErrorCode.GameRunning, ProfilesActions.Duplicate(new ProfileNameArguments(ActiveId()), null, save.Location, Running));
        save.SeedSynthetic(3);
        Switch(save, copy.Id);
        Assert.Equal(start, save.State());
    }

    [Fact]
    public void DeleteKeepsAFinalBackupThatRestoresTheProfile()
    {
        using var save = new ScratchSaveFixture("delete");
        save.SeedSynthetic(1);
        string main = ActiveId();
        ProfileEntry second = Create(save, "Second");
        Switch(save, second.Id);
        save.SeedSynthetic(6);
        string secondSave = save.State();
        Switch(save, main);
        string mainSave = save.State();
        AssertRefused(ErrorCode.ProfileActive, ProfilesActions.Delete(new ProfileArguments(main), null, save.Location, NotRunning));
        AssertRefused(ErrorCode.GameRunning, ProfilesActions.Delete(new ProfileArguments(second.Id), null, save.Location, Running));
        var deleted = (DeletedProfileEntry)Ok(ProfilesActions.Delete(new ProfileArguments(second.Id), null, save.Location, NotRunning)).Data![ProfilesActions.DeletedKey]!;
        Assert.True(deleted.Intact);
        Assert.Equal("Second", deleted.Name);
        Assert.Single(Profiles());
        Assert.Equal(deleted.Backup, Deleted().Single().Backup);
        Assert.Equal(mainSave, save.State());
        AssertRefused(ErrorCode.ProfileActive, ProfilesActions.Delete(new ProfileArguments(main), null, save.Location, NotRunning));
        ProfileEntry restored = Entry(ProfilesActions.RestoreDeleted(new DeletedProfileArguments(deleted.Backup), null, save.Location, NotRunning));
        Assert.Equal(second.Id, restored.Id);
        Assert.Equal("Second", restored.Name);
        Assert.True(restored.HasStoredSave);
        Assert.Empty(Deleted());
        Switch(save, second.Id);
        Assert.Equal(secondSave, save.State());
    }

    [Fact]
    public void ADeleteWhoseFinalBackupFailsKeepsTheProfile()
    {
        using var save = new ScratchSaveFixture("delete-failed");
        save.SeedSynthetic(1);
        string main = ActiveId();
        string second = Create(save, "Second").Id;
        Switch(save, second);
        Switch(save, main);
        Assert.True(ProfileStoreConnection.HasSlot(second));
        var hooks = new SavesActions.SaveTestHooks(BeforeBackupCheck: folder => File.AppendAllText(Path.Combine(folder, "had_key.txt"), "x"));
        AssertRefused(ErrorCode.SaveBackupFailed, ProfilesActions.Delete(new ProfileArguments(second), null, save.Location, NotRunning, hooks));
        Assert.Contains(Profiles(), profile => profile.Id == second && profile.HasStoredSave);
        Assert.True(ProfileStoreConnection.HasSlot(second));
        Assert.Empty(Deleted());
        Assert.False(Directory.Exists(SaveBackupConnection.DeletedRoot) && Directory.EnumerateDirectories(SaveBackupConnection.DeletedRoot, "*.writing", SearchOption.AllDirectories).Any());
    }

    [Fact]
    public void ASwitchThatFailsInsideTheSentinelPutsTheSaveBack()
    {
        using var save = new ScratchSaveFixture("switch-failed");
        save.SeedSynthetic(4);
        string start = save.State();
        string main = ActiveId();
        string second = Create(save, "Second").Id;
        var hooks = new SavesActions.SaveTestHooks(BeforeBackupCheck: folder =>
        {
            if (folder.StartsWith(ProfileStoreConnection.Root, StringComparison.OrdinalIgnoreCase))
            {
                File.AppendAllText(Path.Combine(folder, "had_key.txt"), "x");
            }
        });
        ActionResult failed = ProfilesActions.Switch(new ProfileArguments(second), null, save.Location, NotRunning, hooks);
        AssertRefused(ErrorCode.SaveBackupFailed, failed);
        Assert.Contains("was put back and checked", failed.Error!.Message);
        Assert.Equal(start, save.State());
        Assert.False(SessionConnection.SentinelExists());
        Assert.Equal(main, ActiveId());
        Assert.False(ProfileStoreConnection.HasSlot(main));
        Switch(save, second);
        Assert.False(save.KeyExists());
    }

    [Fact]
    public void ABrokenStoreStillHasAnActiveProfileAndKeepsIt()
    {
        using var save = new ScratchSaveFixture("broken-store");
        save.SeedSynthetic(2);
        string start = save.State();
        string main = ActiveId();
        SaveBackupEntry backup = (SaveBackupEntry)((SaveOperationResult)Ok(SavesActions.BackUp(new SaveBackupArguments(), null, save.Location, NotRunning)).Data![SavesActions.OperationKey]!).Backup!;
        string writing = ProfileStoreConnection.BeginSlot(main)!;
        Assert.True(SaveFolderConnection.CopyLayout(backup.Folder, writing));
        Assert.True(ProfileStoreConnection.FinishSlot(main));
        Assert.True(ProfileStoreConnection.WriteActive(new ActiveProfileRecord("profile-20200101-000000", DateTimeOffset.UtcNow)));
        Assert.Equal(main, ActiveId());
        AssertRefused(ErrorCode.ProfileActive, ProfilesActions.Delete(new ProfileArguments(main), null, save.Location, NotRunning));
        Assert.Single(Profiles());
        Ok(SavesActions.BackUp(new SaveBackupArguments(), null, save.Location, NotRunning));
        Assert.Equal(start, save.State());
    }

    [Fact]
    public void PurgeRemovesAKeptBackupForGood()
    {
        using var save = new ScratchSaveFixture("purge");
        save.SeedSynthetic(1);
        string start = save.State();
        ProfileEntry second = Create(save, "Second");
        var deleted = (DeletedProfileEntry)Ok(ProfilesActions.Delete(new ProfileArguments(second.Id), null, save.Location, NotRunning)).Data![ProfilesActions.DeletedKey]!;
        Assert.False(deleted.Fingerprint!.HadKey);
        AssertRefused(ErrorCode.InvalidArgument, ProfilesActions.Purge(new DeletedProfileArguments(), null, save.Location, NotRunning));
        AssertRefused(ErrorCode.BackupNotFound, ProfilesActions.Purge(new DeletedProfileArguments(@"..\..\x"), null, save.Location, NotRunning));
        Assert.Equal(deleted.Backup, Ok(ProfilesActions.Purge(new DeletedProfileArguments(deleted.Backup), null, save.Location, NotRunning)).Data![ProfilesActions.PurgedKey]);
        Assert.Empty(Deleted());
        AssertRefused(ErrorCode.BackupNotFound, ProfilesActions.RestoreDeleted(new DeletedProfileArguments(deleted.Backup), null, save.Location, NotRunning));
        Assert.Equal(start, save.State());
    }
}
