// FILE: launcher/App/Screens/HomeSessionWording.cs
// WHAT: The pure sentences of Home's Play cluster (BUILD_PROMPT 5.1): the session card's step words, its running line and timer text, the Force quit sheet, Play's help texts, the words around a refusal (the one Repair button, the recovery follow-up), and the welcome toast; Phase 6: the mods steps, the mods count after the summary, and which refusals show Open Mods (H2) (the Android cluster's sentences are launcher/App/Screens/HomeAndroidWording.cs).
// ROLE: Screens
// TALKS TO: launcher/Core/Actions/PlayActions.cs, launcher/Core/Actions/ModApplyActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/SessionSummary.cs
// EDIT HERE: the concept's texts are the constants in SETUP (launcher/concept/launcher-concept.html: startPlay, endPlay, the forceQuitBtn sheet); the summary sentence itself comes from the core (SessionSummary.Sentence).

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using EEH.Core.Actions;
using EEH.Core.Shapes;

namespace EEH.Launcher.Screens;

public static class HomeSessionWording
{
    public const string StartingLine = "Starting the game";
    public const string RunningLine = "Playing. The launcher comes back when the game closes.";
    public const string ForceQuitTitle = "Force quit the game?";
    public const string ForceQuitBody = "Progress since the last in-game save may be lost. The backup from before this session stays available in Saves.";
    public const string ForceQuitConfirm = "Force quit";
    public const string ForceQuitName = "Force quit the game";
    public const string ForceQuitWaitHelp = "Force quit is offered once the game is running.";
    public const string ForcingLine = "Force quitting the game";
    public const string PlayHelp = "Starts the game with the active profile. Your save is backed up first.";
    public const string PlayNoInstallHelp = "Choose the game folder in Game files first.";
    public const string PlayBusyHelp = "Wait for the current session or repair to finish.";
    public const string RepairLabel = "Repair";
    public const string RepairName = "Repair the offline patch";
    public const string RepairingLine = "Repairing the offline patch";
    public const string WelcomeToast = "Welcome back";
    public const string RecoveryFollowUp = "Open Saves to keep the current save or restore the backup.";
    public const string RecoveryRunningLine = "The last game session did not end normally and the game is still running. Close it, then open Saves to keep the current save or restore the backup.";
    public const string AnswerNoteFirst = "Open Saves and answer the note about the last session first.";
    public const string NoResult = "Play returned no result.";
    public const string OpenModsLabel = "Open Mods";
    public const string OpenModsName = "Open Mods to choose";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The session card's line for each progress step of play (the step names are PlayActions' copies of the core's).
    public static string StepSentence(string step) => step switch
    {
        PlayActions.CheckingPatchStep => "Checking the offline patch",
        PlayActions.BackingUpStep => "Backing up your save",
        PlayActions.CheckingBackupStep => "Checking the backup of your save",
        PlayActions.StartingGameStep => "Save backed up. Starting the game",
        ModApplyActions.CheckingModsStep => "Checking your mods",
        ModApplyActions.ApplyingModsStep => "Applying your mods",
        _ => StartingLine,
    };

    // The concept's timer: minutes and two-digit seconds ("0:00", "1:05", "75:00"); never negative.
    public static string TimerText(TimeSpan elapsed)
    {
        long seconds = Math.Max(0, (long)elapsed.TotalSeconds);
        return string.Create(CultureInfo.InvariantCulture, $"{seconds / 60}:{seconds % 60:00}");
    }

    // A refusal as Home's line: the core's message, with the way out added where the message alone leaves the user stuck.
    public static string RefusalLine(ActionResult result) => result.Error?.Code switch
    {
        null => NoResult,
        ErrorCode.RecoveryPending => $"{result.Error.Message} {AnswerNoteFirst}",
        _ => result.Error.Message,
    };

    // Phase 6: the summary with the mods the session started with ("2 mods applied."), when the profile had any.
    public static string SummaryLine(SessionSummary summary) => summary.Mods is { Applied: > 0 } mods
        ? string.Create(CultureInfo.InvariantCulture, $"{summary.Sentence} {mods.Applied} {(mods.Applied == 1 ? "mod" : "mods")} applied.")
        : summary.Sentence;

    // Phase 6 (H2): the refusals whose way out is in Mods (a damaged file, a blocked list, a record of another folder) show Open Mods instead of Repair.
    public static bool NeedsMods(ErrorCode? code) => code is ErrorCode.ModDamaged or ErrorCode.ModBlocked or ErrorCode.ModInstallMismatch or ErrorCode.ModRecordInvalid;


    // After a session that kept its sentinel: the summary first, then what to do in Saves.
    public static string WithRecovery(string sentence) => $"{sentence} {RecoveryFollowUp}";

    public static string StoppedSentence(string problem) => $"The operation stopped: {problem}";

    // ===== 3. RUN: what executes when this file is used =====
    // (none: launcher/App/Screens/HomeScreen.axaml.cs and launcher/App/Screens/HomeSessionSection.axaml.cs call these)
}
