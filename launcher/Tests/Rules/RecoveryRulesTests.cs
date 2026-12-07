// FILE: launcher/Tests/Rules/RecoveryRulesTests.cs
// WHAT: Tests the recovery rules: a left sentinel is pending, one whose lock another process holds is in progress, a write is refused with OPERATION_IN_PROGRESS before RECOVERY_PENDING, the sentence names the operation and its local start time (or says the record cannot be read), and (Phase 4) a Play sentinel reports whether the game still runs.
// ROLE: Tests
// TALKS TO: launcher/Core/Rules/RecoveryRules.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/RecoveryReport.cs, launcher/Core/Shapes/SaveOperation.cs, launcher/Core/Shapes/SessionKind.cs, launcher/Core/Shapes/SessionSentinel.cs, launcher/Core/Rules/SaveRules.cs, launcher/Core/Shapes/SaveLocation.cs

using EEH.Core.Rules;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public class RecoveryRulesTests
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone("plus-one", TimeSpan.FromHours(1), "plus-one", "plus-one");

    private static SessionSentinel Sentinel(SaveOperation operation, SessionKind kind = SessionKind.Operation) =>
        new(kind, operation, "profile-20261206-213005", null, "20261206_203000", null, SaveRules.WritingSave, new DateTimeOffset(2026, 12, 6, 20, 30, 0, TimeSpan.Zero), 42);

    [Fact]
    public void NoSentinelIsNothing()
    {
        RecoveryReport report = RecoveryRules.Report(false, null, false, null, null);
        Assert.False(report.Pending);
        Assert.False(report.InProgress);
        Assert.Null(RecoveryRules.WriteRefusal(false, null, false, Zone));
    }

    [Fact]
    public void ALeftSentinelIsPendingAndRefusesWrites()
    {
        SessionSentinel sentinel = Sentinel(SaveOperation.ProfileSwitch);
        Assert.True(RecoveryRules.Report(true, sentinel, false, null, null).Pending);
        (ErrorCode code, string message) = RecoveryRules.WriteRefusal(true, sentinel, false, Zone)!.Value;
        Assert.Equal(ErrorCode.RecoveryPending, code);
        Assert.Contains("profile switch started 2026-12-06 21:30", message);
        Assert.Contains("Nothing was changed", message);
    }

    [Fact]
    public void ASentinelWhoseLockIsHeldIsInProgress()
    {
        RecoveryReport report = RecoveryRules.Report(true, Sentinel(SaveOperation.SaveReset), true, null, null);
        Assert.False(report.Pending);
        Assert.True(report.InProgress);
        Assert.Equal(ErrorCode.OperationInProgress, RecoveryRules.WriteRefusal(true, null, true, Zone)!.Value.Code);
        Assert.Equal(ErrorCode.OperationInProgress, RecoveryRules.WriteRefusal(false, null, true, Zone)!.Value.Code);
    }

    [Theory]
    [InlineData(SaveOperation.SaveRestore, SessionKind.Operation, "The save restore started")]
    [InlineData(SaveOperation.SaveReset, SessionKind.Operation, "The save reset started")]
    [InlineData(SaveOperation.RecoverRestore, SessionKind.Operation, "The recovery started")]
    [InlineData(SaveOperation.SaveBackup, SessionKind.Play, "The game session started")]
    public void TheSentenceNamesTheOperation(SaveOperation operation, SessionKind kind, string start)
    {
        Assert.StartsWith(start, RecoveryRules.PendingSentence(Sentinel(operation, kind), Zone));
    }

    [Fact]
    public void AnUnreadableSentinelStillRefusesWrites()
    {
        Assert.Contains("cannot be read", RecoveryRules.PendingSentence(null, Zone));
        Assert.Equal(ErrorCode.RecoveryPending, RecoveryRules.WriteRefusal(true, null, false, Zone)!.Value.Code);
    }

    [Fact]
    public void ThePendingRefusalNamesTheChoiceInPlainWords()
    {
        string message = RecoveryRules.WriteRefusal(true, Sentinel(SaveOperation.SaveRestore), false, Zone)!.Value.Message;
        Assert.Equal("The save restore started 2026-12-06 21:30 did not finish. First choose to keep the current save or to restore the backup from before it. Nothing was changed.", message);
        Assert.DoesNotContain("(recover)", message);
        Assert.Equal(ErrorCode.OperationInProgress, RecoveryRules.InProgressRefusal.Code);
        Assert.Equal(RecoveryRules.InProgressRefusal, RecoveryRules.WriteRefusal(true, null, true, Zone));
    }

    [Fact]
    public void ASentinelFromAnotherSaveLocationIsNamed()
    {
        var here = new SaveLocation(@"HKCU\Software\EEHRestorationTest\a", @"C:\scratch\a", true, true);
        SessionSentinel written = Sentinel(SaveOperation.SaveRestore) with { SaveKey = @"HKEY_CURRENT_USER\Software\EEHRestorationTest\A", SaveFolder = @"c:/scratch/a/" };
        Assert.Null(RecoveryRules.LocationProblem(written, here));
        Assert.Null(RecoveryRules.LocationProblem(Sentinel(SaveOperation.SaveRestore), here));
        Assert.Contains(@"HKCU\Software\EEHRestorationTest\b", RecoveryRules.LocationProblem(written with { SaveKey = @"HKCU\Software\EEHRestorationTest\b" }, here));
        Assert.NotNull(RecoveryRules.LocationProblem(written with { SaveFolder = @"C:\scratch\b" }, here));
        Assert.DoesNotContain("()", RecoveryRules.LocationProblem(written with { SaveKey = null, SaveFolder = @"C:\scratch\b" }, here));
    }

    [Fact]
    public void APlaySentinelReportsWhetherTheGameStillRuns()
    {
        SessionSentinel play = Sentinel(SaveOperation.SaveBackup, SessionKind.Play) with { Operation = null };
        Assert.True(RecoveryRules.Report(true, play, false, null, null, gameRunning: true).GameRunning);
        Assert.False(RecoveryRules.Report(true, play, false, null, null).GameRunning);
        Assert.Null(RecoveryRules.Report(true, Sentinel(SaveOperation.SaveRestore), false, null, null, gameRunning: true).GameRunning);
        Assert.Null(RecoveryRules.Report(false, null, false, null, null, gameRunning: true).GameRunning);
        Assert.Equal("The game session started 2026-12-06 21:30 did not finish. The game is still running; close it before you restore the backup.", RecoveryRules.PendingSentence(play, Zone, gameRunning: true));
        Assert.Equal("The game session started 2026-12-06 21:30 did not finish.", RecoveryRules.PendingSentence(play, Zone));
        Assert.Equal("The save restore started 2026-12-06 21:30 did not finish.", RecoveryRules.PendingSentence(Sentinel(SaveOperation.SaveRestore), Zone, gameRunning: true));
    }
}
