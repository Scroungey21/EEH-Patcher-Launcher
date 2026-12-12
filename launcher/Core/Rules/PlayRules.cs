// FILE: launcher/Core/Rules/PlayRules.cs
// WHAT: Pure decisions of a Play session (BUILD_PROMPT 5.1, 6, 7.1, 7.6): the launch arguments from the profile's display (restoration/tools/eeh/game.py's order), their command-line text, the patch gate, how a session ended and whether its sentinel stays, the one-line summary, the Play sentinel at each step, and the dialog dismissal's timing (game.py's numbers).
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/PatchState.cs, launcher/Core/Shapes/PatchStatus.cs, launcher/Core/Shapes/ProfileDisplay.cs, launcher/Core/Shapes/SaveBackupEntry.cs, launcher/Core/Shapes/SaveLocation.cs, launcher/Core/Shapes/SessionEnding.cs, launcher/Core/Shapes/SessionKind.cs, launcher/Core/Shapes/SessionSentinel.cs, launcher/Core/Rules/SaveRules.cs
// EDIT HERE: the sentences, step names and timings are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class PlayRules
{
    public const string CheckingPatch = "checking-patch";
    public const string BackingUp = SaveRules.BackingUp;
    public const string StartingGame = "starting-game";
    public const string StartingStep = "starting";
    public const string RunningStep = "running";
    public const string ExitedStep = "exited";
    private const string FullscreenFlag = "-screen-fullscreen";
    private const string WidthFlag = "-screen-width";
    private const string HeightFlag = "-screen-height";
    private const string GateMessage = "Play needs the offline patch applied and verified. {0}";
    private const string RepairSentence = "Repair puts it right.";
    private const string RepairWord = "Repair";
    private const string InterruptedMessage = "An earlier repair, remove patch or roll back did not finish.";
    private const string NormalSentence = "Welcome back. The session ended normally and the save was kept.";
    private const string ForceQuitSentence = "The game was force quit. The backup from before the session is in Saves.";
    private const string ErrorSentence = "The game ended with an error (exit code {0}). The backup from before the session is in Saves.";

    // game.py polls every 0.5 s and tries the dialog during the first 30 s of a launch.
    public static readonly TimeSpan DialogWindow = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan DialogPoll = TimeSpan.FromMilliseconds(500);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // ["-screen-fullscreen", "0" windowed or "1", "-screen-width", W, "-screen-height", H], invariant digits.
    public static IReadOnlyList<string> LaunchArguments(ProfileDisplay display)
    {
        return
        [
            FullscreenFlag, display.Windowed ? "0" : "1",
            WidthFlag, display.Width.ToString(CultureInfo.InvariantCulture),
            HeightFlag, display.Height.ToString(CultureInfo.InvariantCulture),
        ];
    }

    // The arguments as one command line: a token holding a space or a quote is quoted (inner quotes doubled as backslash-quote); none does today.
    public static string ArgumentText(IReadOnlyList<string> arguments)
    {
        return string.Join(" ", arguments.Select(Quoted));
    }

    private static string Quoted(string token)
    {
        bool plain = token.Length > 0 && !token.Any(character => char.IsWhiteSpace(character) || character == '"');
        return plain ? token : "\"" + token.Replace("\"", "\\\"") + "\"";
    }

    // Null only for patched_verified with no interrupted journal; anything else is PATCH_NOT_READY with the patch state's own sentence.
    public static (ErrorCode Code, string Message)? GateRefusal(PatchStatus status)
    {
        if (status.State == PatchState.PatchedVerified && status.Interrupted is null)
        {
            return null;
        }
        string why = status.State == PatchState.PatchedVerified ? InterruptedMessage : status.Reason;
        // The reason may already say what Repair does (patched_outdated's "Repair puts the current patch in place."); the sentence is added only when it does not.
        string reason = why.Trim();
        string advice = reason.Contains(RepairWord, StringComparison.Ordinal) ? reason : $"{reason} {RepairSentence}";
        return (ErrorCode.PatchNotReady, string.Format(GateMessage, advice));
    }

    // ForceQuit when the launcher's own kill ended the game; Normal for exit code 0; anything else is an error ending.
    public static SessionEnding EndingOf(bool forceQuitDone, int exitCode)
    {
        if (forceQuitDone)
        {
            return SessionEnding.ForceQuit;
        }
        return exitCode == 0 ? SessionEnding.Normal : SessionEnding.ExitedWithError;
    }

    // A normal end and a confirmed Force quit remove the sentinel (BUILD_PROMPT 5.1 and the concept: the summary, Play free again, the pre-session backup
    // in Saves); an exit with an error (a crash, an outside kill) keeps it for the recovery note.
    public static bool KeepsSentinel(SessionEnding ending) => ending == SessionEnding.ExitedWithError;

    public static string SummarySentence(SessionEnding ending, int exitCode)
    {
        return ending switch
        {
            SessionEnding.Normal => NormalSentence,
            SessionEnding.ForceQuit => ForceQuitSentence,
            _ => string.Format(CultureInfo.InvariantCulture, ErrorSentence, exitCode),
        };
    }

    // The Play sentinel written after the checked backup and before epic.exe starts (step "starting").
    public static SessionSentinel Starting(string profileId, SaveBackupEntry backup, DateTimeOffset now, int launcherProcessId, SaveLocation location, string installFolder)
    {
        return new SessionSentinel(SessionKind.Play, null, profileId, null, backup.Id, backup.Folder, StartingStep, now, launcherProcessId,
            location.Key, location.PersistentFolder, installFolder);
    }

    // The sentinel once epic.exe runs: its process id and start time (shown, never used to stop anything).
    public static SessionSentinel Running(SessionSentinel sentinel, int gameProcessId, DateTimeOffset gameStarted)
    {
        return sentinel with { Step = RunningStep, GameProcessId = gameProcessId, GameStartedUtc = gameStarted };
    }

    // The sentinel kept after an ending that was not normal: the exit code and how it ended.
    public static SessionSentinel Exited(SessionSentinel sentinel, int exitCode, SessionEnding ending)
    {
        return sentinel with { Step = ExitedStep, GameExitCode = exitCode, Ending = ending };
    }

    // Whole seconds between the start and the end (never negative).
    public static long SecondsBetween(DateTimeOffset started, DateTimeOffset ended)
    {
        return Math.Max(0, (long)(ended - started).TotalSeconds);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/PlayActions.cs, launcher/Core/Actions/LaunchOptionsActions.cs and launcher/Tests/Rules/PlayRulesTests.cs)
}
