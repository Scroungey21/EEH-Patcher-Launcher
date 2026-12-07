// FILE: launcher/App/Screens/SavesWording.cs
// WHAT: The sentences the whole Saves screen shares, as constants and pure functions: the progress step lines of every save and profile operation, the stopped line, the empty result, the time text of a backup or a deleted profile (the user's own date and time format), the recovery note's texts, the help of the buttons that wait for the note, and the Save integrity labels and empty lines.
// ROLE: Screens
// TALKS TO: launcher/Core/Actions/SavesActions.cs
// EDIT HERE: the words are the constants; the section-only sentences stay in launcher/App/Screens/SavesBackupsWording.cs and launcher/App/Screens/SavesProfilesWording.cs. Every function is pure.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using EEH.Core.Actions;

namespace EEH.Launcher.Screens;

public static class SavesWording
{
    public const string NoResult = "The operation returned no result.";
    public const string CreatingLine = "Creating the profile";
    public const string RenamingLine = "Renaming the profile";
    public const string PurgingLine = "Removing the kept backup";
    public const string PendingTitle = "The last session ended without closing normally.";
    public const string PendingText = "The save from before it started is kept as a backup. Keep the current save or go back to that one.";
    public const string GameRunningText = "The game from that session is still running. Close it first; Restore backup comes back once it has closed. Keep current works now.";
    public const string InProgressTitle = "Another save operation is running.";
    public const string KeptLine = "The current save is kept. The backup from before the session stays in Backups.";
    public const string RecoveredLine = "The backup from before the session is the save now, checked. The save it replaced is kept as a backup.";
    public const string KeptToast = "Current save kept";
    public const string RecoveredToast = "Backup from before the session restored";
    public const string KeepName = "Keep current save";
    public const string RestoreBackupName = "Restore backup from before the session";
    public const string WaitForNoteHelp = "Answer the note above first";
    public const string NoResultsTitle = "No test results yet";
    public const string NoResultsLine = "The save tests of the restoration harness write them";
    public const string NoInstallLine = "Choose the game folder in Game files to see the latest results.";
    private const string NoBackupText = "The backup from before it cannot be restored{0}, so only Keep current is offered.";

    // The concept's labels of the five save tests (restoration/data/results.jsonl test ids).
    private static readonly Dictionary<string, string> IntegrityLabels = new()
    {
        ["save.restart.persist_progress"] = "Restart keeps mission progress",
        ["save.restart.persist_inventory"] = "Restart keeps bought items",
        ["save.restart.persist_currency"] = "Restart keeps gold",
        ["save.kill"] = "Save survives a forced kill",
        ["save.reset"] = "Reset and restore round trip",
    };

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // One line per progress step of the save and profile operations (the step names are SavesActions' copies of SaveRules).
    public static string StepSentence(string step) => step switch
    {
        SavesActions.BackingUpStep => "Backing up the current save",
        SavesActions.CheckingBackupStep => "Checking the backup against its record",
        SavesActions.ExportingStep => "Copying the save",
        SavesActions.WritingSaveStep => "Writing the save",
        SavesActions.CheckingSaveStep => "Checking the written save",
        SavesActions.PuttingBackStep => "Putting the save back from the backup",
        SavesActions.StoringSlotStep => "Keeping the save of the profile left",
        SavesActions.CopyingStep => "Copying the profile's save",
        _ => step,
    };

    public static string StoppedSentence(string problem) => $"The operation stopped: {problem}";

    // A local time in the user's own short date and long time ("G" of the current culture), as Windows shows times.
    public static string TimeText(DateTime time) => time.ToString("G", CultureInfo.CurrentCulture);

    // The recovery note's text when the backup from before the session cannot be restored (why, when known).
    public static string NoBackupLine(string? problem) => string.Format(NoBackupText, problem is null ? string.Empty : $" ({problem.TrimEnd('.')})");

    public static string IntegrityLabel(string test) => IntegrityLabels.GetValueOrDefault(test, test);

    // ===== 3. RUN: what executes when this file is used =====
    // (none: launcher/App/Screens/SavesScreen.axaml.cs, its two sections and their wording files call these)
}
