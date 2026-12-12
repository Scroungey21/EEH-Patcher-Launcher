// FILE: launcher/Tests/Rules/PlayRulesTests.cs
// WHAT: Tests the Play rules: the launch arguments in game.py's order for windowed and fullscreen, their command-line text (quoting only when needed), the patch gate (only patched_verified without an interrupted journal passes; the refusal carries the state's sentence), the endings and which keep the sentinel (only an exit with an error: a normal end and a confirmed Force quit remove it), the summary sentences, and the Play sentinel at each step.
// ROLE: Tests
// TALKS TO: launcher/Core/Rules/PlayRules.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/PatchJournal.cs, launcher/Core/Shapes/PatchOperation.cs, launcher/Core/Shapes/PatchState.cs, launcher/Core/Shapes/PatchStatus.cs, launcher/Core/Shapes/ProfileDisplay.cs, launcher/Core/Shapes/SaveBackupEntry.cs, launcher/Core/Shapes/SaveLocation.cs, launcher/Core/Shapes/SaveOperation.cs, launcher/Core/Shapes/SessionEnding.cs, launcher/Core/Shapes/SessionKind.cs, launcher/Core/Shapes/SessionSentinel.cs

using EEH.Core.Rules;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public class PlayRulesTests
{
    private static PatchStatus Status(PatchState state, string reason = "Because.", PatchJournal? interrupted = null)
    {
        return new PatchStatus(state, reason, null, null, null, null, null, null, null, interrupted);
    }

    [Fact]
    public void LaunchArgumentsFollowGamePyOrder()
    {
        Assert.Equal(["-screen-fullscreen", "1", "-screen-width", "1920", "-screen-height", "1080"], PlayRules.LaunchArguments(new ProfileDisplay(1920, 1080, false)));
        Assert.Equal(["-screen-fullscreen", "0", "-screen-width", "1280", "-screen-height", "720"], PlayRules.LaunchArguments(new ProfileDisplay(1280, 720, true)));
    }

    [Fact]
    public void ArgumentTextQuotesOnlyWhenNeeded()
    {
        Assert.Equal("-screen-fullscreen 0 -screen-width 1280 -screen-height 720", PlayRules.ArgumentText(PlayRules.LaunchArguments(new ProfileDisplay(1280, 720, true))));
        Assert.Equal("a \"b c\" \"d\\\"e\" \"\"", PlayRules.ArgumentText(["a", "b c", "d\"e", ""]));
    }

    [Fact]
    public void OnlyAVerifiedPatchWithoutAnInterruptedJournalPasses()
    {
        Assert.Null(PlayRules.GateRefusal(Status(PatchState.PatchedVerified)));
        var outdated = PlayRules.GateRefusal(Status(PatchState.PatchedOutdated, "Assembly-CSharp.dll is an earlier patched build."));
        Assert.Equal(ErrorCode.PatchNotReady, outdated!.Value.Code);
        Assert.Equal("Play needs the offline patch applied and verified. Assembly-CSharp.dll is an earlier patched build. Repair puts it right.", outdated.Value.Message);
        foreach (PatchState state in new[] { PatchState.NotFound, PatchState.Original, PatchState.Modified })
        {
            Assert.Equal(ErrorCode.PatchNotReady, PlayRules.GateRefusal(Status(state))!.Value.Code);
        }
        var journal = new PatchJournal(PatchOperation.Repair, "C:\\Game", null, "writing", DateTimeOffset.UnixEpoch, 1, []);
        var interrupted = PlayRules.GateRefusal(Status(PatchState.PatchedVerified, interrupted: journal));
        Assert.Equal(ErrorCode.PatchNotReady, interrupted!.Value.Code);
        Assert.Contains("did not finish", interrupted.Value.Message);
    }

    // Phase 5: the Superseded row's reason already says "Repair puts the current patch in place", so the gate does not add its own Repair sentence.
    [Fact]
    public void TheGateSaysRepairOnce()
    {
        var superseded = PlayRules.GateRefusal(Status(PatchState.PatchedOutdated, "The live helper is older. Repair puts the current patch in place."));
        Assert.Equal("Play needs the offline patch applied and verified. The live helper is older. Repair puts the current patch in place.", superseded!.Value.Message);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(superseded.Value.Message, "Repair"));
    }

    [Fact]
    public void EndingsAndTheSentinel()
    {
        Assert.Equal(SessionEnding.Normal, PlayRules.EndingOf(false, 0));
        Assert.Equal(SessionEnding.ExitedWithError, PlayRules.EndingOf(false, 3));
        Assert.Equal(SessionEnding.ExitedWithError, PlayRules.EndingOf(false, -1));
        Assert.Equal(SessionEnding.ForceQuit, PlayRules.EndingOf(true, 0));
        Assert.Equal(SessionEnding.ForceQuit, PlayRules.EndingOf(true, -1));
        Assert.False(PlayRules.KeepsSentinel(SessionEnding.Normal));
        Assert.False(PlayRules.KeepsSentinel(SessionEnding.ForceQuit));
        Assert.True(PlayRules.KeepsSentinel(SessionEnding.ExitedWithError));
    }

    [Fact]
    public void SummarySentences()
    {
        Assert.Equal("Welcome back. The session ended normally and the save was kept.", PlayRules.SummarySentence(SessionEnding.Normal, 0));
        Assert.Equal("The game was force quit. The backup from before the session is in Saves.", PlayRules.SummarySentence(SessionEnding.ForceQuit, -1));
        Assert.Equal("The game ended with an error (exit code 3). The backup from before the session is in Saves.", PlayRules.SummarySentence(SessionEnding.ExitedWithError, 3));
    }

    [Fact]
    public void TheSentinelAtEachStep()
    {
        var backup = new SaveBackupEntry("20261207_120000", "profile-1", DateTime.UnixEpoch, null, "C:\\data\\backups\\saves\\profile-1\\20261207_120000", null, true, null);
        var location = new SaveLocation("HKCU\\Software\\EEHRestorationTest\\x", "C:\\scratch\\LocalLow", true, true);
        DateTimeOffset now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);
        SessionSentinel starting = PlayRules.Starting("profile-1", backup, now, 42, location, "C:\\Game");
        Assert.Equal((SessionKind.Play, (SaveOperation?)null, "starting", "20261207_120000", "C:\\Game"), (starting.Kind, starting.Operation, starting.Step, starting.BackupId, starting.InstallFolder));
        Assert.Equal((location.Key, location.PersistentFolder, 42), (starting.SaveKey, starting.SaveFolder, starting.ProcessId));
        Assert.Null(starting.GameProcessId);
        SessionSentinel running = PlayRules.Running(starting, 4321, now.AddSeconds(1));
        Assert.Equal(("running", 4321, now.AddSeconds(1)), (running.Step, running.GameProcessId, running.GameStartedUtc));
        SessionSentinel exited = PlayRules.Exited(running, 3, SessionEnding.ExitedWithError);
        Assert.Equal(("exited", 3, SessionEnding.ExitedWithError, 4321), (exited.Step, exited.GameExitCode, exited.Ending, exited.GameProcessId));
        Assert.Equal(61, PlayRules.SecondsBetween(now, now.AddSeconds(61.7)));
        Assert.Equal(0, PlayRules.SecondsBetween(now, now.AddSeconds(-5)));
    }
}
