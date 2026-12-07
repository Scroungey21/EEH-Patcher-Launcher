// FILE: launcher/Core/Rules/RecoveryRules.cs
// WHAT: Pure decisions about the session sentinel (BUILD_PROMPT 6.5; launcher/ARCHITECTURE.md section 7, Phase 3 session sentinel): whether a left sentinel is a crash (pending) or a running operation (in progress), the refusal a save write gets because of it (and the one in-progress refusal of every save write), whether its backup belongs to the save location of this run, the one sentence that describes it, and (Phase 4) whether the report says a game left by a Play sentinel still runs.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/RecoveryChoice.cs, launcher/Core/Shapes/RecoveryReport.cs, launcher/Core/Shapes/SaveBackupEntry.cs, launcher/Core/Shapes/SaveLocation.cs, launcher/Core/Shapes/SaveOperation.cs, launcher/Core/Shapes/SessionKind.cs, launcher/Core/Shapes/SessionSentinel.cs, launcher/Core/Rules/SaveLocationRules.cs
// EDIT HERE: the sentences are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class RecoveryRules
{
    private const string PendingMessage = "{0} First choose to keep the current save or to restore the backup from before it. Nothing was changed.";
    private const string InProgressMessage = "Another save or profile operation is running; wait for it to finish. Nothing was changed.";
    private const string PendingSentenceFormat = "The {0} started {1} did not finish.";
    private const string UnreadableSentence = "A save operation did not finish (its record cannot be read).";
    private const string ElsewhereMessage = "The unfinished operation wrote the save {0}, not the save this run uses ({1}), so its backup is not written here; keep the current save instead, or run with that save location. Nothing was changed.";
    private const string GameRunningSentence = " The game is still running; close it before you restore the backup.";
    private const string TimeFormat = "yyyy-MM-dd HH:mm";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // present: session.sentinel exists (sentinel is null when it cannot be read). heldByOther: another process holds session.lock. gameRunning (Phase 4):
    // an epic.exe runs now; reported only for a Play sentinel (null otherwise, so an operation's report is unchanged).
    public static RecoveryReport Report(bool present, SessionSentinel? sentinel, bool heldByOther, SaveBackupEntry? backup, RecoveryChoice? resolved, bool gameRunning = false)
    {
        bool? running = sentinel?.Kind == SessionKind.Play ? gameRunning : null;
        return new RecoveryReport(present && !heldByOther, present && heldByOther, sentinel, backup, resolved, running);
    }

    // The refusal of a save write: OPERATION_IN_PROGRESS while another process holds the lock, RECOVERY_PENDING for a left sentinel, else null.
    public static (ErrorCode Code, string Message)? WriteRefusal(bool present, SessionSentinel? sentinel, bool heldByOther, TimeZoneInfo zone)
    {
        if (heldByOther)
        {
            return InProgressRefusal;
        }
        return present ? (ErrorCode.RecoveryPending, string.Format(PendingMessage, PendingSentence(sentinel, zone))) : null;
    }

    // The refusal while another process holds session.lock or the save's own lock (one sentence for every save and profile write).
    public static (ErrorCode Code, string Message) InProgressRefusal => (ErrorCode.OperationInProgress, InProgressMessage);

    // Why the sentinel's backup must not be written into location, or null: the sentinel names another save key or folder (a sentinel without a
    // location, from before the Phase 3 fix stage, is judged by its backup's own record alone).
    public static string? LocationProblem(SessionSentinel sentinel, SaveLocation location)
    {
        bool elsewhere = (sentinel.SaveKey is not null && !SaveLocationRules.SameKey(sentinel.SaveKey, location.Key))
            || (sentinel.SaveFolder is not null && !SaveLocationRules.SameFolder(sentinel.SaveFolder, location.PersistentFolder));
        string written = string.Join(" and ", new[] { sentinel.SaveKey, sentinel.SaveFolder }.Where(part => part is not null));
        return elsewhere ? string.Format(ElsewhereMessage, written, $"{location.Key} and {location.PersistentFolder}") : null;
    }

    // "The profile switch started 2026-12-06 21:30 did not finish." (local time of the zone passed in). For a Play sentinel whose game still runs
    // (gameRunning), " The game is still running; close it before you restore the backup." follows; otherwise the Phase 3 sentence is unchanged.
    public static string PendingSentence(SessionSentinel? sentinel, TimeZoneInfo zone, bool gameRunning = false)
    {
        if (sentinel is null)
        {
            return UnreadableSentence;
        }
        string when = TimeZoneInfo.ConvertTime(sentinel.StartedUtc, zone).ToString(TimeFormat, CultureInfo.InvariantCulture);
        string still = gameRunning && sentinel.Kind == SessionKind.Play ? GameRunningSentence : string.Empty;
        return string.Format(PendingSentenceFormat, WordsOf(sentinel), when) + still;
    }

    private static string WordsOf(SessionSentinel sentinel)
    {
        if (sentinel.Kind == SessionKind.Play)
        {
            return "game session";
        }
        return sentinel.Operation switch
        {
            SaveOperation.SaveRestore => "save restore",
            SaveOperation.SaveReset => "save reset",
            SaveOperation.ProfileSwitch => "profile switch",
            SaveOperation.RecoverRestore => "recovery",
            _ => "save operation",
        };
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/SaveWriteActions.cs, launcher/Core/Actions/SavesActions.cs and launcher/Tests/Rules/RecoveryRulesTests.cs)
}
