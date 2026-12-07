// FILE: launcher/Tests/Actions/RecoverActionsTests.cs
// WHAT: Tests the crash sentinel on scratch saves: a crash right after the sentinel is written (the hook half-writes the save and throws) leaves RECOVERY_PENDING for restore, reset, switch and create while Back up now still works; recover without a choice only reports; recover restore puts the backup from before the crash back byte for byte (and its before_recover backup is kept); recover keep removes the sentinel and leaves the save as it is; a choice with nothing pending is ok.
// ROLE: Tests
// TALKS TO: launcher/Core/Actions/ProfilesActions.cs, launcher/Core/Actions/SavesActions.cs, launcher/Core/Connections/SessionConnection.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/ProfileArguments.cs, launcher/Core/Shapes/ProfileEntry.cs, launcher/Core/Shapes/ProfileNameArguments.cs, launcher/Core/Shapes/RecoverArguments.cs, launcher/Core/Shapes/RecoveryChoice.cs, launcher/Core/Shapes/RecoveryReport.cs, launcher/Core/Shapes/SaveBackupArguments.cs, launcher/Core/Shapes/SaveBackupReason.cs, launcher/Core/Shapes/SaveOperation.cs, launcher/Core/Shapes/SaveOperationResult.cs, launcher/Core/Shapes/SaveResetArguments.cs, launcher/Core/Shapes/SaveRestoreArguments.cs, launcher/Tests/Actions/SavesCollection.cs, launcher/Tests/Actions/ScratchSaveFixture.cs

using EEH.Core.Actions;
using EEH.Core.Connections;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

[Collection(SavesCollection.Name)]
public class RecoverActionsTests
{
    private static readonly Func<bool> NotRunning = () => false;

    private static SaveOperationResult Operation(ActionResult result)
    {
        Assert.True(result.Ok, result.Error?.Code + ": " + result.Error?.Message);
        return (SaveOperationResult)result.Data![SavesActions.OperationKey]!;
    }

    private static RecoveryReport Report(ActionResult result)
    {
        Assert.True(result.Ok, result.Error?.Code + ": " + result.Error?.Message);
        return (RecoveryReport)result.Data![SavesActions.RecoveryKey]!;
    }

    // A restore of an older backup that "crashes" after the sentinel: the hook deletes the live key (a half-done write) and throws. Returns the save
    // the backup was taken of (the one recover restore must give back).
    private static (string BeforeCrash, string Older) CrashDuringRestore(ScratchSaveFixture save)
    {
        save.SeedSynthetic(1);
        string older = Operation(SavesActions.BackUp(new SaveBackupArguments(), null, save.Location, NotRunning)).Backup!.Id;
        save.SeedSynthetic(2);
        string beforeCrash = save.State();
        var hooks = new SavesActions.SaveTestHooks(AfterSentinelWritten: () =>
        {
            Assert.Equal(0, ScratchSaveFixture.Reg("delete", save.Location.Key, "/f"));
            throw new InvalidOperationException("simulated crash");
        });
        Assert.Throws<InvalidOperationException>(() => SavesActions.Restore(new SaveRestoreArguments(Backup: older), null, save.Location, NotRunning, hooks));
        Assert.True(SessionConnection.SentinelExists());
        Assert.False(save.KeyExists());
        return (beforeCrash, older);
    }

    [Fact]
    public void ACrashLeavesRecoveryPendingButBackUpNowWorks()
    {
        using var save = new ScratchSaveFixture("crash");
        string older = CrashDuringRestore(save).Older;
        string halfDone = save.State();
        Assert.Equal(ErrorCode.RecoveryPending, SavesActions.Restore(new SaveRestoreArguments(Backup: older), null, save.Location, NotRunning).Error!.Code);
        Assert.Equal(ErrorCode.RecoveryPending, SavesActions.Reset(new SaveResetArguments(), null, save.Location, NotRunning).Error!.Code);
        Assert.Equal(ErrorCode.RecoveryPending, ProfilesActions.Create(new ProfileNameArguments(Name: "Other"), null, save.Location, NotRunning).Error!.Code);
        Assert.Equal(halfDone, save.State());
        Assert.Equal(SaveBackupReason.Manual, Operation(SavesActions.BackUp(new SaveBackupArguments(), null, save.Location, NotRunning)).Backup!.Reason);
        RecoveryReport report = Report(SavesActions.Recover(new RecoverArguments(), null, save.Location, NotRunning));
        Assert.True(report.Pending);
        Assert.Equal(SaveOperation.SaveRestore, report.Sentinel!.Operation);
        Assert.True(report.Backup!.Intact);
        Assert.Equal(SaveBackupReason.BeforeRestore, report.Backup.Reason);
        Assert.True(((RecoveryReport)SavesActions.GetState(save.Location).Data![SavesActions.RecoveryKey]!).Pending);
    }

    [Fact]
    public void RecoverRestorePutsTheSaveFromBeforeTheCrashBack()
    {
        using var save = new ScratchSaveFixture("recover-restore");
        string beforeCrash = CrashDuringRestore(save).BeforeCrash;
        ActionResult recovered = SavesActions.Recover(new RecoverArguments(RecoveryChoice.Restore), null, save.Location, NotRunning);
        RecoveryReport report = Report(recovered);
        Assert.False(report.Pending);
        Assert.Equal(RecoveryChoice.Restore, report.Resolved);
        Assert.Equal(beforeCrash, save.State());
        Assert.False(SessionConnection.SentinelExists());
        SaveOperationResult operation = (SaveOperationResult)recovered.Data![SavesActions.OperationKey]!;
        Assert.Equal(SaveBackupReason.BeforeRecover, operation.Backup!.Reason);
        Assert.False(operation.Before.HadKey);
        Assert.True(Directory.Exists(operation.Backup.Folder));
        Operation(SavesActions.Reset(new SaveResetArguments(), null, save.Location, NotRunning));
    }

    [Fact]
    public void RecoverKeepLeavesTheSaveAsItIs()
    {
        using var save = new ScratchSaveFixture("recover-keep");
        CrashDuringRestore(save);
        string halfDone = save.State();
        RecoveryReport report = Report(SavesActions.Recover(new RecoverArguments(RecoveryChoice.Keep), null, save.Location, NotRunning));
        Assert.Equal(RecoveryChoice.Keep, report.Resolved);
        Assert.False(report.Pending);
        Assert.False(SessionConnection.SentinelExists());
        Assert.Equal(halfDone, save.State());
        Assert.True(report.Backup!.Intact);
        Operation(SavesActions.Restore(new SaveRestoreArguments(Backup: report.Backup.Id), null, save.Location, NotRunning));
    }

    [Fact]
    public void ACrashDuringASwitchIsRecoveredToTheProfileLeft()
    {
        using var save = new ScratchSaveFixture("recover-switch");
        save.SeedSynthetic(3);
        string start = save.State();
        ActionResult created = ProfilesActions.Create(new ProfileNameArguments(Name: "Second"), null, save.Location, NotRunning);
        string second = ((ProfileEntry)created.Data![ProfilesActions.ProfileKey]!).Id;
        var hooks = new SavesActions.SaveTestHooks(AfterSentinelWritten: () => throw new InvalidOperationException("simulated crash"));
        Assert.Throws<InvalidOperationException>(() => ProfilesActions.Switch(new ProfileArguments(second), null, save.Location, NotRunning, hooks));
        Assert.Equal(ErrorCode.RecoveryPending, ProfilesActions.Switch(new ProfileArguments(second), null, save.Location, NotRunning).Error!.Code);
        Report(SavesActions.Recover(new RecoverArguments(RecoveryChoice.Restore), null, save.Location, NotRunning));
        Assert.Equal(start, save.State());
        Assert.NotEqual(second, ProfilesActions.List().Data![ProfilesActions.ActiveProfileKey]);
    }

    [Fact]
    public void AChoiceWithNothingPendingIsOk()
    {
        using var save = new ScratchSaveFixture("recover-none");
        RecoveryReport report = Report(SavesActions.Recover(new RecoverArguments(RecoveryChoice.Restore), null, save.Location, NotRunning));
        Assert.False(report.Pending);
        Assert.Null(report.Resolved);
        Assert.Null(SavesActions.Recover(new RecoverArguments(RecoveryChoice.Restore), null, save.Location, NotRunning).Data![SavesActions.OperationKey]);
    }
}
