// FILE: launcher/Core/Actions/PlayActions.cs
// WHAT: The Play action group (BUILD_PROMPT 5.1, 6, 7.1; CLI play): detect, the install's lock and the machine-wide game-session lock for the whole session, the patch gate, then under the save guards (GAME_RUNNING, session.lock, RECOVERY_PENDING) the profile's display checked, a checked before_play backup, session.sentinel, the profile's switches written into eeh_flags.json (Phase 5: refused before the backup without the switch catalogue, or when the patch cannot switch and the profile has a switch off, an all-on profile's file written even then; the start stopped when the write fails; the file stays after the session), the mods (Phase 6, only with mod state: checked with every refusal before the backup under the mods lock, applied at the seam after the switch file, a failure removing the sentinel, the lock released before the start; the summary counts them), the profile's ReShade wish, epic.exe started with the display arguments (not when a Force quit came first), the Unity dialog's Play! pressed, the wait (Force quit through the held process only), and the ending: the sentinel removed after a normal quit or a confirmed Force quit, kept after an exit with an error, one summary. Also the return-to-launcher setting (BUILD_PROMPT 5.9).
// ROLE: Actions
// TALKS TO: launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/DialogOutcome.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/FlagCatalogue.cs, launcher/Core/Shapes/Install.cs, launcher/Core/Shapes/PatchStatus.cs, launcher/Core/Shapes/PlayArguments.cs, launcher/Core/Shapes/Profile.cs, launcher/Core/Shapes/ProfileDisplay.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Shapes/ReshadeState.cs, launcher/Core/Shapes/SaveBackupEntry.cs, launcher/Core/Shapes/SaveBackupReason.cs, launcher/Core/Shapes/SaveLocation.cs, launcher/Core/Shapes/SessionEnding.cs, launcher/Core/Shapes/SessionLine.cs, launcher/Core/Shapes/SessionSentinel.cs, launcher/Core/Shapes/SessionState.cs, launcher/Core/Shapes/SessionSummary.cs, launcher/Core/Rules/PlayRules.cs, launcher/Core/Rules/SaveRules.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/GameSessionConnection.cs, launcher/Core/Connections/GameWindowConnection.cs, launcher/Core/Connections/PatchFolderConnection.cs, launcher/Core/Connections/ProcessJobConnection.cs, launcher/Core/Connections/SessionConnection.cs, launcher/Core/Actions/InstallActions.cs, launcher/Core/Actions/LaunchOptionsActions.cs, launcher/Core/Actions/PatchActions.cs, launcher/Core/Actions/ProfileStoreActions.cs, launcher/Core/Actions/SaveExportActions.cs, launcher/Core/Actions/SaveWriteActions.cs, launcher/Core/Actions/PatchWriteActions.cs, launcher/Core/Rules/DisplayRules.cs, launcher/Core/Rules/FlagFileRules.cs, launcher/Core/Actions/FlagFileActions.cs, launcher/Core/Actions/ModApplyActions.cs, launcher/Core/Shapes/ModSessionCounts.cs
// EDIT HERE: the order is Play (checks) then Session (backup, sentinel) then Run (start, dialog, wait) then End; the sentences are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Diagnostics;
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

public static class PlayActions
{
    public const string SessionKey = "session";
    public const string ReturnToLauncherKey = "returnToLauncher";
    // The progress steps a screen may show (Screens may not import Rules).
    public const string CheckingPatchStep = PlayRules.CheckingPatch;
    public const string BackingUpStep = PlayRules.BackingUp;
    public const string CheckingBackupStep = SaveRules.CheckingBackup;
    public const string StartingGameStep = PlayRules.StartingGame;
    private const string DisplayMessage = "The display size stored in the profile {0} cannot be used: {1} Choose a size in Gameplay and graphics.";
    private const string CancelledMessage = "Force quit was asked for before the game started, so it was not started. Your save was not changed; the backup from before is in Saves.";
    private const string SentinelMessage = "The session record {0} could not be written, so the game was not started. The backup from before is in Saves.";
    private const string StartFailedMessage = "The game could not be started: {0}. Your save was not changed; the backup from before is in Saves.";
    private const string FlagsMessage = "The switch file could not be written, so the game was not started: {0} Your save was not changed; the backup from before is in Saves.";
    private const string SettingsMessage = "The setting could not be saved in the launcher's settings.json.";

    // What one Play carries from step to step: the install, the arguments, the two progress sinks and the Force quit token, then (filled as it goes)
    // the switch catalogue and the capability guard's answer (the gate's), the profile, the backup, the display, the ReShade state and the
    // sentinel. Nested like SaveWriteActions.SaveContext: it carries sinks.
    private sealed record PlayContext(Install Install, PlayArguments Arguments, IProgress<ProgressLine>? Progress, IProgress<SessionLine>? Session,
        CancellationToken ForceQuit, FlagCatalogue? Catalogue = null, string? FlagsProblem = null, string ProfileId = "", string BackupId = "", ProfileDisplay? Display = null,
        ReshadeState Reshade = ReshadeState.NotInstalled, SessionSentinel? Sentinel = null, ModSessionCounts? Mods = null);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // play: the whole session, start to exit. Refusals (nothing written, no game started): INSTALL_NOT_FOUND, OPERATION_IN_PROGRESS (the install's lock or
    // the machine-wide game-session lock), PATCH_NOT_READY, then the save guards' GAME_RUNNING, OPERATION_IN_PROGRESS and RECOVERY_PENDING, then
    // PROFILE_NOT_FOUND, DISPLAY_INVALID, FLAGS_UNSUPPORTED (Phase 5), SAVE_BACKUP_FAILED, FLAGS_WRITE_FAILED, CANCELLED (a Force quit before the start),
    // GAME_START_FAILED. Every ending of a started game is
    // ok with {"session": SessionSummary}. Test seams only: location, gameRunning (any epic.exe) and patchStatus (the gate's patch state); no switch
    // bypasses the gate.
    public static ActionResult Play(PlayArguments arguments, IProgress<ProgressLine>? progress, IProgress<SessionLine>? session,
        CancellationToken forceQuit = default, SaveLocation? location = null, Func<bool>? gameRunning = null, Func<Install, PatchStatus>? patchStatus = null)
    {
        ActionResult detected = InstallActions.Detect(arguments.Path);
        if (!detected.Ok)
        {
            return detected;
        }
        var install = (Install)detected.Data![InstallActions.InstallKey]!;
        using IDisposable? held = PatchFolderConnection.LockInstall(FileSystemConnection.FinalPath(install.Folder));
        using IDisposable? oneGame = held is null ? null : SessionConnection.LockGameSession();
        FlagCatalogue? catalogue = FlagFileActions.Catalogue();
        (ActionResult? refused, string? flagsProblem) = held is null || oneGame is null
            ? (ActionResult.Failure(ErrorCode.OperationInProgress, PatchWriteActions.InstallBusyMessage), null)
            : Gate(install, progress, patchStatus ?? PatchActions.StatusOf, catalogue);
        (SaveWriteActions.SaveContext? context, ActionResult? failure) = refused is null ? SaveWriteActions.ContextOf(location, gameRunning, progress, null) : (null, refused);
        if (context is null)
        {
            DataFolderConnection.AppendLogLine($"PlayActions.Play: {install.Folder}: refused {failure!.Error!.Code}: {failure.Error.Message}");
            return failure;
        }
        var play = new PlayContext(install, arguments, progress, session, forceQuit, catalogue, flagsProblem);
        return SaveWriteActions.Guarded(context, true, true, "play", work => Session(work, play));
    }
    // The patch gate, computed now (never cached): PATCH_NOT_READY unless patched_verified with no interrupted operation. Also the capability guard's
    // answer for the same state (null when the switches work).
    private static (ActionResult? Refused, string? FlagsProblem) Gate(Install install, IProgress<ProgressLine>? progress, Func<Install, PatchStatus> patchStatus, FlagCatalogue? catalogue)
    {
        progress?.Report(new ProgressLine(PlayRules.CheckingPatch, 0, 1));
        PatchStatus status = patchStatus(install);
        var refusal = PlayRules.GateRefusal(status);
        string? flagsProblem = FlagFileRules.SupportProblem(catalogue, status);
        DataFolderConnection.AppendLogLine($"PlayActions.Gate: {install.Folder}: {status.State}{(status.Interrupted is null ? "" : ", interrupted")}: {(refusal is null ? "ready" : "refused")}; switches {(flagsProblem is null ? "supported" : "not supported")}");
        if (refusal is not null)
        {
            return (ActionResult.Failure(refusal.Value.Code, refusal.Value.Message), flagsProblem);
        }
        progress?.Report(new ProgressLine(PlayRules.CheckingPatch, 1, 1));
        return (null, flagsProblem);
    }

    // Under the save guards: the active profile (PROFILE_NOT_FOUND), its display (DISPLAY_INVALID for a hand-edited size graphics-set would refuse) and
    // its switches (FLAGS_UNSUPPORTED), its checked before_play backup (older ones pruned), then the starting-game step (the sentinel, eeh_flags.json
    // (FLAGS_WRITE_FAILED removes the sentinel), the mods seam, the ReShade wish), so every progress line
    // comes before the first session line (ARCHITECTURE.md section 8); then Run.
    private static ActionResult Session(SaveWriteActions.SaveContext context, PlayContext play)
    {
        (PlayContext? ready, ActionResult? failure) = Prepare(context, play);
        return ready is null ? failure! : Run(ready);
    }

    // Everything before the start, with Phase 6's mods lock held from the mods check to the seam and released before Run (so a mod install still works
    // during a game): the profile and the mods check (refusals before the backup), the backup, the sentinel, the switches, the mods applied (a failure
    // removes the sentinel, as a flags failure does), the ReShade wish.
    private static (PlayContext? Ready, ActionResult? Failure) Prepare(SaveWriteActions.SaveContext context, PlayContext play)
    {
        (Profile? profile, ActionResult? refused) = PlayableProfile(play);
        (ModApplyActions.ModPlayGate? mods, ActionResult? modsRefused) = profile is null ? (null, null) : ModApplyActions.PlayCheck(play.Install.Folder, profile, play.Progress, context.GameRunning);
        using IDisposable? heldMods = mods;
        (SaveBackupEntry? backup, ActionResult? failure) = profile is null || modsRefused is not null ? (null, modsRefused ?? refused) : SaveExportActions.TakeBackup(context, profile.Id, SaveBackupReason.BeforePlay);
        if (profile is null || backup is null)
        {
            return (null, failure!);
        }
        SaveWriteActions.Prune(profile.Id, [backup.Id]);
        play.Progress?.Report(new ProgressLine(PlayRules.StartingGame, 0, 1));
        SessionSentinel sentinel = PlayRules.Starting(profile.Id, backup, DateTimeOffset.UtcNow, ProcessJobConnection.CurrentProcessId, context.Location, play.Install.Folder);
        if (!SessionConnection.WriteSentinel(sentinel))
        {
            return (null, ActionResult.Failure(ErrorCode.Internal, string.Format(SentinelMessage, SessionConnection.SentinelPath)));
        }
        (ModSessionCounts? counts, ActionResult? stopped) = mods is null ? (null, WriteFlags(play, profile)) : FlagsThenMods(play, profile, mods);
        if (stopped is not null)
        {
            SessionConnection.DeleteSentinel();
            return (null, stopped);
        }
        DataFolderConnection.AppendLogLine($"PlayActions.Session: profile {profile.Id}, backup {backup.Id}; mods: {(counts is null ? "no mod state" : $"{counts.Applied} applied, {counts.Restored} restored")}");
        ReshadeState reshade = LaunchOptionsActions.ApplyReshadeWish(play.Install.Folder, profile.Reshade);
        play.Progress?.Report(new ProgressLine(PlayRules.StartingGame, 1, 1));
        return (play with { ProfileId = profile.Id, BackupId = backup.Id, Display = profile.Display, Reshade = reshade, Sentinel = sentinel, Mods = counts }, null);
    }

    // The switch file, then (Phase 6) the mods applied at the seam.
    private static (ModSessionCounts? Counts, ActionResult? Failure) FlagsThenMods(PlayContext play, Profile profile, ModApplyActions.ModPlayGate mods)
    {
        return WriteFlags(play, profile) is { } flagsFailure ? (null, flagsFailure) : ModApplyActions.PlayApply(mods, profile.Id);
    }

    // The active profile, or the refusal: PROFILE_NOT_FOUND, DISPLAY_INVALID for a stored size graphics-set would refuse (a hand-edited profile.json), or
    // FLAGS_UNSUPPORTED without the switch catalogue, or when the patch cannot switch and the profile has a switch off (Phase 5: never a game with changes
    // the profile turned off, nor one reading a switch file an earlier profile left).
    private static (Profile? Profile, ActionResult? Failure) PlayableProfile(PlayContext play)
    {
        IReadOnlyList<Profile> profiles = ProfileStoreActions.Profiles();
        Profile? profile = ProfileStoreActions.Find(profiles, ProfileStoreActions.ActiveId(profiles));
        if (profile is null)
        {
            return (null, ProfileStoreActions.NoActiveProfileFailure());
        }
        var invalid = DisplayRules.Refusal(profile.Display.Width, profile.Display.Height);
        if (invalid is not null)
        {
            return (null, ActionResult.Failure(invalid.Value.Code, string.Format(DisplayMessage, profile.Id, invalid.Value.Message)));
        }
        var unsupported = FlagFileRules.PlayRefusal(play.Catalogue, play.FlagsProblem, FlagFileRules.Effective(profile.Flags, play.Catalogue), profile.Name);
        return unsupported is null ? (profile, null) : (null, ActionResult.Failure(unsupported.Value.Code, unsupported.Value.Message));
    }

    // Phase 5: the profile's full map written into eeh_flags.json (the file stays after the session for a direct start); a write that fails is
    // FLAGS_WRITE_FAILED. Also while the guard fails (PlayableProfile let only an all-on profile through): a helper that reads the file then never meets an
    // earlier profile's stale map, and one that does not read it is unchanged. PlayableProfile refused a Play without a catalogue.
    private static ActionResult? WriteFlags(PlayContext play, Profile profile)
    {
        FlagCatalogue catalogue = play.Catalogue!;
        string? problem = FlagFileActions.WriteFile(play.Install.Folder, FlagFileRules.Effective(profile.Flags, catalogue), catalogue);
        return problem is null ? null : ActionResult.Failure(ErrorCode.FlagsWriteFailed, string.Format(FlagsMessage, problem));
    }

    // A Force quit asked for before the start ends it here (CANCELLED, no game); otherwise starts epic.exe (GAME_START_FAILED removes the sentinel), and
    // only once it runs reports the starting and running lines and records it running; presses the dialog's Play!, waits for the end; then End.
    private static ActionResult Run(PlayContext play)
    {
        if (play.ForceQuit.IsCancellationRequested)
        {
            SessionConnection.DeleteSentinel();
            DataFolderConnection.AppendLogLine("PlayActions.Run: Force quit was asked for before the start; the game was not started");
            return ActionResult.Failure(ErrorCode.Cancelled, CancelledMessage);
        }
        ProfileDisplay display = play.Display!;
        IReadOnlyList<string> launchArguments = PlayRules.LaunchArguments(display);
        using GameSessionConnection? game = GameSessionConnection.Start(play.Install.Folder, PlayRules.ArgumentText(launchArguments), DateTimeOffset.UtcNow, out string? problem);
        if (game is null)
        {
            SessionConnection.DeleteSentinel();
            return ActionResult.Failure(ErrorCode.GameStartFailed, string.Format(StartFailedMessage, problem));
        }
        play.Session?.Report(new SessionLine(SessionState.Starting));
        SessionSentinel running = PlayRules.Running(play.Sentinel!, game.ProcessId, game.StartedUtc);
        SessionConnection.WriteSentinel(running);
        play.Session?.Report(new SessionLine(SessionState.Running, game.ProcessId));
        DialogOutcome dialog = play.Arguments.DismissDialog ? DismissDialog(game, display.Windowed, play.ForceQuit) : DialogOutcome.LeftToCaller;
        int? exitCode = game.WaitForExit(play.ForceQuit);
        return End(play with { Sentinel = running }, game, dialog, exitCode ?? -1, launchArguments);
    }
    // game.py's dismissal timing: every 0.5 s during the first 30 s, until Play! is pressed, the game ends or a Force quit is asked for.
    private static DialogOutcome DismissDialog(GameSessionConnection game, bool windowed, CancellationToken forceQuit)
    {
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < PlayRules.DialogWindow && !forceQuit.IsCancellationRequested)
        {
            if (GameWindowConnection.PressConfigurationPlay(game.ProcessId, windowed))
            {
                return DialogOutcome.Dismissed;
            }
            if (game.WaitFor(PlayRules.DialogPoll, forceQuit))
            {
                break;
            }
        }
        DataFolderConnection.AppendLogLine($"PlayActions.DismissDialog: process {game.ProcessId}: no configuration dialog was pressed (not seen)");
        return DialogOutcome.NotSeen;
    }

    // The ending: a normal quit and a confirmed Force quit remove the sentinel (BUILD_PROMPT 5.1: the pre-session backup stays in Saves), an exit with an
    // error (a crash or an outside kill) keeps it (step exited, exit code, ending) for the recovery note; the exited line and the summary.
    private static ActionResult End(PlayContext play, GameSessionConnection game, DialogOutcome dialog, int exitCode, IReadOnlyList<string> launchArguments)
    {
        SessionEnding ending = PlayRules.EndingOf(game.ForceQuitDone, exitCode);
        bool kept = PlayRules.KeepsSentinel(ending)
            ? SessionConnection.WriteSentinel(PlayRules.Exited(play.Sentinel!, exitCode, ending)) || SessionConnection.SentinelExists()
            : !SessionConnection.DeleteSentinel();
        DateTimeOffset ended = DateTimeOffset.UtcNow;
        play.Session?.Report(new SessionLine(SessionState.Exited, null, exitCode, dialog, ending));
        var summary = new SessionSummary(play.ProfileId, play.BackupId, game.ProcessId, launchArguments, play.Reshade, game.StartedUtc, ended,
            PlayRules.SecondsBetween(game.StartedUtc, ended), exitCode, ending, dialog, kept, PlayRules.SummarySentence(ending, exitCode), play.Mods);
        DataFolderConnection.AppendLogLine($"PlayActions.End: process {game.ProcessId} exit {exitCode}, {ending}, dialog {dialog}, {summary.Seconds} s, sentinel {(kept ? "kept" : "removed")}");
        return ActionResult.Success(new Dictionary<string, object?> { [SessionKey] = summary });
    }

    // BUILD_PROMPT 5.9 "return to launcher when the game closes": settings.json returnToLauncher, null meaning on.
    public static bool ReturnToLauncher() => DataFolderConnection.ReadSettings().ReturnToLauncher ?? true;

    // App only (no CLI command): stores the setting, keeping the others.
    public static ActionResult SetReturnToLauncher(bool on)
    {
        bool written = DataFolderConnection.WriteSettings(DataFolderConnection.ReadSettings() with { ReturnToLauncher = on });
        return written
            ? ActionResult.Success(new Dictionary<string, object?> { [ReturnToLauncherKey] = on })
            : ActionResult.Failure(ErrorCode.Internal, SettingsMessage);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Cli/Program.cs and the Home screen)
}
