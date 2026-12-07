// FILE: launcher/Tests/Actions/PlayActionsTests.cs
// WHAT: Tests play end to end on the fake test game in scratch fake installs and scratch saves (never the real game or save; the patch gate through its seam unless a test checks the real gate): a normal quit (Play! pressed, the exact arguments and working folder, a checked before_play backup, the session lines in order, the sentinel removed), a crash (exit 3, sentinel kept, recovery pending with the game not running, a second Play refused, recover restore bringing the save from before the session back), a Force quit through the token (only the held process ended, the sentinel removed, the backup kept), a Force quit before the start (CANCELLED, nothing started), and the refusals GAME_RUNNING (the save guards' sentence), PATCH_NOT_READY, OPERATION_IN_PROGRESS (the install's lock and the game-session lock, one sentence), DISPLAY_INVALID for a hand-edited size, PROFILE_NOT_FOUND for an unreadable active profile (no "Main" adopted over it, and never swapped for a readable one), an unwritable sentinel (no .writing left) and GAME_START_FAILED (no session line), dismissDialog false, and the profile's ReShade wish applied before the start.
// ROLE: Tests
// TALKS TO: launcher/Core/Actions/PlayActions.cs, launcher/Core/Actions/ProfilesActions.cs, launcher/Core/Actions/SavesActions.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/GameWindowConnection.cs, launcher/Core/Connections/PatchFolderConnection.cs, launcher/Core/Connections/ProfileStoreConnection.cs, launcher/Core/Connections/ReshadeConnection.cs, launcher/Core/Connections/SessionConnection.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/DialogOutcome.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/Install.cs, launcher/Core/Shapes/PatchState.cs, launcher/Core/Shapes/PatchStatus.cs, launcher/Core/Shapes/PlayArguments.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Shapes/RecoverArguments.cs, launcher/Core/Shapes/RecoveryChoice.cs, launcher/Core/Shapes/RecoveryReport.cs, launcher/Core/Shapes/ReshadeState.cs, launcher/Core/Shapes/SaveBackupEntry.cs, launcher/Core/Shapes/SaveBackupReason.cs, launcher/Core/Shapes/SaveListArguments.cs, launcher/Core/Shapes/SessionEnding.cs, launcher/Core/Shapes/SessionKind.cs, launcher/Core/Shapes/SessionLine.cs, launcher/Core/Shapes/SessionState.cs, launcher/Core/Shapes/SessionSummary.cs, launcher/Tests/Actions/FakeGameFixture.cs, launcher/Tests/Actions/GameFolderFixture.cs, launcher/Tests/Actions/SavesCollection.cs, launcher/Tests/Actions/ScratchSaveFixture.cs, launcher/Core/Actions/LaunchOptionsActions.cs, launcher/Core/Shapes/Profile.cs, launcher/Core/Connections/SaveBackupConnection.cs, launcher/Core/Shapes/ProfileNameArguments.cs

using System.Text.Json;
using EEH.Core.Actions;
using EEH.Core.Connections;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

[Collection(SavesCollection.Name)]
public class PlayActionsTests
{
    private static readonly Func<bool> NotRunning = () => false;
    private static readonly Func<Install, PatchStatus> Verified = _ => new PatchStatus(PatchState.PatchedVerified, "Verified.", null, null, null, null, null, null);
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);
    private const string BusySentence = "Another repair, remove patch, roll back, ReShade switch or game session is running; wait for it to finish. Nothing was changed.";

    // Records progress and session lines in the order they come.
    private sealed class LineSink : IProgress<ProgressLine>, IProgress<SessionLine>
    {
        private readonly Lock guard = new();
        public List<object> Lines { get; } = [];

        public void Report(ProgressLine value) { lock (guard) { Lines.Add(value); } }

        public void Report(SessionLine value) { lock (guard) { Lines.Add(value); } }

        public List<SessionLine> Sessions() { lock (guard) { return Lines.OfType<SessionLine>().ToList(); } }
    }

    private static Dictionary<string, object?> Control(ScratchSaveFixture save, string key, object value) => new()
    {
        [key] = value, ["touchSaveKey"] = save.Location.Key, ["touchSaveFolder"] = save.Folder,
    };

    private static SessionSummary Summary(ActionResult result)
    {
        Assert.True(result.Ok, result.Error?.Code + ": " + result.Error?.Message);
        return (SessionSummary)result.Data![PlayActions.SessionKey]!;
    }

    private static ActionResult Play(FakeGameFixture fake, ScratchSaveFixture save, LineSink? lines = null, CancellationToken? forceQuit = null, bool dismiss = true) =>
        PlayActions.Play(new PlayArguments(fake.Folder, dismiss), lines, lines, forceQuit ?? TestContext.Current.CancellationToken, save.Location, NotRunning, Verified);

    private static IReadOnlyList<SaveBackupEntry> Backups() => (IReadOnlyList<SaveBackupEntry>)SavesActions.ListBackups(new SaveListArguments()).Data![SavesActions.BackupsKey]!;

    [Fact]
    public void ANormalQuitRemovesTheSentinelAndKeepsTheBackup()
    {
        using var save = new ScratchSaveFixture("play-normal");
        save.SeedSynthetic(1);
        string before = save.State();
        using var fake = new FakeGameFixture(Control(save, "exitAfterSeconds", 1));
        var lines = new LineSink();
        SessionSummary summary = Summary(Play(fake, save, lines));
        Assert.Equal((SessionEnding.Normal, 0, DialogOutcome.Dismissed, false), (summary.Ending, summary.ExitCode, summary.Dialog, summary.SentinelKept));
        Assert.Equal("Welcome back. The session ended normally and the save was kept.", summary.Sentence);
        Assert.False(SessionConnection.SentinelExists());
        Assert.Contains("play-clicked", fake.EventNames());
        JsonElement started = fake.WaitForEvent("started", Patience)!.Value;
        Assert.Equal(summary.ProcessId, started.GetProperty("processId").GetInt32());
        Assert.Equal(["-screen-fullscreen", "1", "-screen-width", "1920", "-screen-height", "1080"], summary.Arguments);
        Assert.Equal(summary.Arguments, started.GetProperty("arguments").EnumerateArray().Select(item => item.GetString()!));
        Assert.Equal(Path.GetFullPath(fake.Folder).TrimEnd('\\'), Path.GetFullPath(started.GetProperty("workingDirectory").GetString()!).TrimEnd('\\'), ignoreCase: true);
        SaveBackupEntry backup = Backups()[0];
        Assert.Equal((summary.BackupId, SaveBackupReason.BeforePlay, true), (backup.Id, backup.Reason, backup.Intact));
        Assert.NotEqual(before, save.State());
        Assert.Equal([SessionState.Starting, SessionState.Running, SessionState.Exited], lines.Sessions().Select(line => line.State));
        Assert.Equal(summary.ProcessId, lines.Sessions()[1].ProcessId);
        Assert.Equal((0, SessionEnding.Normal, DialogOutcome.Dismissed), (lines.Sessions()[2].ExitCode, lines.Sessions()[2].Ending, lines.Sessions()[2].Dialog));
        Assert.Equal(["checking-patch", "backing-up", "checking-backup", "starting-game"], lines.Lines.OfType<ProgressLine>().Select(line => line.Step).Distinct());
        Assert.True(lines.Lines.FindLastIndex(line => line is ProgressLine) < lines.Lines.FindIndex(line => line is SessionLine), "every progress line comes before the first session line");
    }

    [Fact]
    public void ACrashKeepsTheSentinelAndRecoverRestoreBringsTheSaveBack()
    {
        using var save = new ScratchSaveFixture("play-crash");
        save.SeedSynthetic(2);
        string before = save.State();
        using var fake = new FakeGameFixture(Control(save, "crashAfterSeconds", 1));
        SessionSummary summary = Summary(Play(fake, save));
        Assert.Equal((SessionEnding.ExitedWithError, 3, true), (summary.Ending, summary.ExitCode, summary.SentinelKept));
        Assert.NotEqual(before, save.State());
        RecoveryReport report = (RecoveryReport)SavesActions.Recover(new RecoverArguments(), null, save.Location, NotRunning).Data![SavesActions.RecoveryKey]!;
        Assert.True(report.Pending);
        Assert.Equal((SessionKind.Play, "exited", 3, SessionEnding.ExitedWithError, false), (report.Sentinel!.Kind, report.Sentinel.Step, report.Sentinel.GameExitCode, report.Sentinel.Ending, report.GameRunning));
        Assert.Equal(summary.BackupId, report.Backup!.Id);
        Assert.True(((RecoveryReport)SavesActions.Recover(new RecoverArguments(), null, save.Location, () => true).Data![SavesActions.RecoveryKey]!).GameRunning);
        Assert.Equal(ErrorCode.RecoveryPending, Play(fake, save).Error!.Code);
        Assert.Single(fake.StartedProcessIds());
        Assert.True(SavesActions.Recover(new RecoverArguments(RecoveryChoice.Restore), null, save.Location, NotRunning).Ok);
        Assert.Equal(before, save.State());
        Assert.False(SessionConnection.SentinelExists());
    }

    [Fact]
    public async Task ForceQuitEndsOnlyTheGameItStarted()
    {
        using var save = new ScratchSaveFixture("play-force");
        using var fake = new FakeGameFixture(new Dictionary<string, object?> { ["ignoreClose"] = true });
        using var bystanderInstall = new FakeGameFixture(new Dictionary<string, object?> { ["dialog"] = false });
        var bystander = bystanderInstall.StartDirect();
        using var forceQuit = new CancellationTokenSource();
        Task<ActionResult> playing = Task.Run(() => Play(fake, save, null, forceQuit.Token));
        Assert.NotNull(fake.WaitForEvent("game-window-shown", Patience));
        forceQuit.Cancel();
        SessionSummary summary = Summary(await playing.WaitAsync(Patience, TestContext.Current.CancellationToken));
        Assert.Equal((SessionEnding.ForceQuit, -1, false), (summary.Ending, summary.ExitCode, summary.SentinelKept));
        Assert.Equal("The game was force quit. The backup from before the session is in Saves.", summary.Sentence);
        Assert.False(bystander.HasExited);
        // Review finding 13: a confirmed Force quit removes the sentinel (BUILD_PROMPT 5.1); its before_play backup stays listed in Saves.
        Assert.False(SessionConnection.SentinelExists());
        Assert.False(((RecoveryReport)SavesActions.Recover(new RecoverArguments(), null, save.Location, NotRunning).Data![SavesActions.RecoveryKey]!).Pending);
        Assert.Equal((summary.BackupId, SaveBackupReason.BeforePlay), (Backups()[0].Id, Backups()[0].Reason));
    }

    [Fact]
    public void RefusalsWriteNothingAndStartNothing()
    {
        using var save = new ScratchSaveFixture("play-refused");
        using var fake = new FakeGameFixture();
        ActionResult running = PlayActions.Play(new PlayArguments(fake.Folder), null, null, TestContext.Current.CancellationToken, save.Location, () => true, Verified);
        // Review finding 1: Play's GAME_RUNNING is the save guards' one refusal and sentence.
        Assert.Equal((ErrorCode.GameRunning, "Close the game first: epic.exe is running. The save was not touched."), (running.Error!.Code, running.Error.Message));
        var outdated = new PatchStatus(PatchState.PatchedOutdated, "Assembly-CSharp.dll is an earlier patched build.", null, null, null, null, null, null);
        ActionResult gated = PlayActions.Play(new PlayArguments(fake.Folder), null, null, TestContext.Current.CancellationToken, save.Location, NotRunning, _ => outdated);
        Assert.Equal(ErrorCode.PatchNotReady, gated.Error!.Code);
        Assert.Contains("earlier patched build", gated.Error.Message);
        Assert.Equal(ErrorCode.PatchNotReady, PlayActions.Play(new PlayArguments(fake.Folder), null, null, TestContext.Current.CancellationToken, save.Location, NotRunning).Error!.Code);
        using (IDisposable? held = PatchFolderConnection.LockInstall(FileSystemConnection.FinalPath(fake.Folder)))
        {
            Assert.Equal((ErrorCode.OperationInProgress, BusySentence), (Play(fake, save).Error!.Code, Play(fake, save).Error!.Message));
        }
        // Review finding 21: the machine-wide game-session lock (another install's Play holds it) refuses before the GAME_RUNNING check.
        using (IDisposable? oneGame = SessionConnection.LockGameSession())
        {
            Assert.NotNull(oneGame);
            Assert.Equal((ErrorCode.OperationInProgress, BusySentence), (Play(fake, save).Error!.Code, Play(fake, save).Error!.Message));
        }
        Assert.Equal(ErrorCode.InstallNotFound, PlayActions.Play(new PlayArguments(Path.Combine(fake.Folder, "nothing")), null, null, TestContext.Current.CancellationToken, save.Location, NotRunning, Verified).Error!.Code);
        Assert.False(SessionConnection.SentinelExists());
        Assert.Empty(Backups());
        Assert.Empty(fake.StartedProcessIds());
    }

    [Fact]
    public void AGameThatCannotStartLeavesNoSentinel()
    {
        using var save = new ScratchSaveFixture("play-start-failed");
        using var install = new GameFolderFixture(withRestoration: false);
        var lines = new LineSink();
        ActionResult result = PlayActions.Play(new PlayArguments(install.Folder), lines, lines, TestContext.Current.CancellationToken, save.Location, NotRunning, Verified);
        Assert.Equal(ErrorCode.GameStartFailed, result.Error!.Code);
        Assert.Contains("The game could not be started", result.Error.Message);
        // Review finding 25: the starting line comes only once the game was started, so a start failure leaves no session line at all.
        Assert.Empty(lines.Sessions());
        Assert.False(SessionConnection.SentinelExists());
        Assert.Equal(SaveBackupReason.BeforePlay, Backups()[0].Reason);
    }

    // Review finding 20: a Force quit asked for before the start starts nothing (CANCELLED) and leaves no sentinel; the checked backup stays.
    [Fact]
    public void AForceQuitBeforeTheStartStartsNothing()
    {
        using var save = new ScratchSaveFixture("play-early-force");
        using var fake = new FakeGameFixture();
        using var forceQuit = new CancellationTokenSource();
        forceQuit.Cancel();
        var lines = new LineSink();
        ActionResult result = PlayActions.Play(new PlayArguments(fake.Folder), lines, lines, forceQuit.Token, save.Location, NotRunning, Verified);
        Assert.Equal(ErrorCode.Cancelled, result.Error!.Code);
        Assert.Empty(fake.StartedProcessIds());
        Assert.Empty(lines.Sessions());
        Assert.False(SessionConnection.SentinelExists());
        Assert.Equal(SaveBackupReason.BeforePlay, Backups()[0].Reason);
    }

    // Review finding 23: a hand-edited display size that graphics-set would refuse never reaches the game's command line.
    [Fact]
    public void AnInvalidStoredDisplayIsRefusedBeforeAnything()
    {
        using var save = new ScratchSaveFixture("play-display");
        using var fake = new FakeGameFixture();
        string active = (string)ProfilesActions.List().Data![ProfilesActions.ActiveProfileKey]!;
        Profile profile = ProfileStoreConnection.ReadProfile(active)!;
        Assert.True(ProfileStoreConnection.WriteProfile(profile with { Display = profile.Display with { Width = -5 } }));
        ActionResult result = Play(fake, save);
        Assert.Equal(ErrorCode.DisplayInvalid, result.Error!.Code);
        Assert.Contains(active, result.Error.Message);
        Assert.Empty(fake.StartedProcessIds());
        Assert.Empty(Backups());
        Assert.False(SessionConnection.SentinelExists());
    }

    // Review finding 22: an active profile whose profile.json does not read is named, never replaced by a newly adopted "Main".
    [Fact]
    public void AnUnreadableActiveProfileIsNamedNotReplaced()
    {
        using var save = new ScratchSaveFixture("play-unreadable");
        using var fake = new FakeGameFixture();
        string active = (string)ProfilesActions.List().Data![ProfilesActions.ActiveProfileKey]!;
        string json = Path.Combine(ProfileStoreConnection.ProfileFolder(active), "profile.json");
        string broken = System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(json), "\"width\":\\s*\\d+", "\"width\": \"wide\"");
        Assert.Contains("\"wide\"", broken);
        File.WriteAllText(json, broken);
        foreach (ActionResult result in new[] { LaunchOptionsActions.Read(fake.Folder), Play(fake, save) })
        {
            Assert.Equal(ErrorCode.ProfileNotFound, result.Error!.Code);
            Assert.Contains(active, result.Error.Message);
        }
        Assert.Equal([active], ProfileStoreConnection.ProfileIds());
        Assert.Equal(active, ProfileStoreConnection.ReadActive()!.ProfileId);
        Assert.Empty(fake.StartedProcessIds());
        Assert.Empty(SaveBackupConnection.TakenIds(active));
    }

    // Review finding 22, with a readable profile beside it: the unreadable active profile is still named, never swapped for the readable one.
    [Fact]
    public void AnUnreadableActiveProfileIsNotSwappedForAnother()
    {
        using var save = new ScratchSaveFixture("play-unreadable-two");
        using var fake = new FakeGameFixture();
        string active = (string)ProfilesActions.List().Data![ProfilesActions.ActiveProfileKey]!;
        Assert.True(ProfilesActions.Create(new ProfileNameArguments(Name: "Second"), null, save.Location, NotRunning).Ok);
        string json = Path.Combine(ProfileStoreConnection.ProfileFolder(active), "profile.json");
        File.WriteAllText(json, "{ not json");
        string seen = string.Join(", ", ProfileStoreConnection.ProfileIds()) + " active " + ProfileStoreConnection.ReadActive()?.ProfileId;
        foreach (Func<ActionResult> action in new Func<ActionResult>[] { () => LaunchOptionsActions.Read(fake.Folder), () => Play(fake, save) })
        {
            ActionResult result = action();
            Assert.False(result.Ok, $"expected PROFILE_NOT_FOUND for {active}; the store held {seen}, now {string.Join(", ", ProfileStoreConnection.ProfileIds())}");
            Assert.Equal(ErrorCode.ProfileNotFound, result.Error!.Code);
            Assert.Contains(active, result.Error.Message);
        }
        Assert.Equal(active, ProfileStoreConnection.ReadActive()!.ProfileId);
        Assert.Empty(fake.StartedProcessIds());
        Assert.Empty(SaveBackupConnection.TakenIds(active));
    }

    // Review finding 24: a sentinel that cannot be written starts nothing and leaves no session.sentinel.writing behind.
    [Fact]
    public void ASentinelThatCannotBeWrittenLeavesNoWritingFile()
    {
        using var save = new ScratchSaveFixture("play-sentinel");
        using var fake = new FakeGameFixture();
        Directory.CreateDirectory(SessionConnection.SentinelPath);
        ActionResult result = Play(fake, save);
        Assert.Equal(ErrorCode.Internal, result.Error!.Code);
        Assert.False(File.Exists(SessionConnection.SentinelPath + ".writing"));
        Assert.Empty(fake.StartedProcessIds());
        Directory.Delete(SessionConnection.SentinelPath);
    }

    [Fact]
    public async Task TheDialogCanBeLeftToTheCaller()
    {
        using var save = new ScratchSaveFixture("play-dialog");
        using var fake = new FakeGameFixture(new Dictionary<string, object?> { ["exitAfterSeconds"] = 1 });
        Task<ActionResult> playing = Task.Run(() => Play(fake, save, dismiss: false));
        int processId = fake.WaitForEvent("dialog-shown", Patience)!.Value.GetProperty("processId").GetInt32();
        await Task.Delay(1500, TestContext.Current.CancellationToken);
        Assert.DoesNotContain("play-clicked", fake.EventNames());
        Assert.True(GameWindowConnection.PressConfigurationPlay(processId));
        SessionSummary summary = Summary(await playing.WaitAsync(Patience, TestContext.Current.CancellationToken));
        Assert.Equal((DialogOutcome.LeftToCaller, SessionEnding.Normal), (summary.Dialog, summary.Ending));
    }

    [Fact]
    public void TheProfilesReshadeWishIsAppliedNeverRefused()
    {
        using var save = new ScratchSaveFixture("play-reshade");
        using var fake = new FakeGameFixture(new Dictionary<string, object?> { ["exitAfterSeconds"] = 1 });
        File.WriteAllBytes(Path.Combine(fake.Folder, "d3d9.dll.eeh-disabled"), "stand-in ReShade"u8.ToArray());
        Assert.Equal(ReshadeState.On, Summary(Play(fake, save)).Reshade);
        Assert.True(File.Exists(Path.Combine(fake.Folder, "d3d9.dll")));
        string active = (string)ProfilesActions.List().Data![ProfilesActions.ActiveProfileKey]!;
        Assert.True(ProfileStoreConnection.WriteProfile(ProfileStoreConnection.ReadProfile(active)! with { Reshade = false }));
        Assert.Equal(ReshadeState.Off, Summary(Play(fake, save)).Reshade);
        Assert.Equal((false, true), ReshadeConnection.Files(fake.Folder));
        File.WriteAllBytes(Path.Combine(fake.Folder, "d3d9.dll"), "another"u8.ToArray());
        Assert.Equal(ReshadeState.Conflict, Summary(Play(fake, save)).Reshade);
    }
}
