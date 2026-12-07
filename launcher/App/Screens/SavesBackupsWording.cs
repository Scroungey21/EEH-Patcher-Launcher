// FILE: launcher/App/Screens/SavesBackupsWording.cs
// WHAT: Every sentence of the Saves screen's save section ("Save of this profile" and Backups), as constants and pure functions of the action results: the reason words of a backup, its title and line, the kept count, the sheet texts of Reset save and Restore, and the status line and toast of Back up now, Reset save and Restore.
// ROLE: Screens
// TALKS TO: launcher/App/Screens/SavesWording.cs, launcher/Core/Actions/SavesActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/SaveBackupEntry.cs, launcher/Core/Shapes/SaveBackupReason.cs, launcher/Core/Shapes/SaveOperationResult.cs
// EDIT HERE: the concept's words (launcher/concept/launcher-concept.html #screen-saves and its click handlers) are kept where they are true today; "before every launch" waits for Play (Phase 4), so the section note and the empty list name what makes backups now. Every function is pure.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Actions;
using EEH.Core.Shapes;

namespace EEH.Launcher.Screens;

public static class SavesBackupsWording
{
    public const string ResetTitle = "Reset this profile's save?";
    public const string ResetBody = "The game will start like a first launch. The current save is backed up first and can be restored from Backups.";
    public const string ResetConfirm = "Reset save";
    public const string RestoreTitle = "Restore this backup?";
    public const string RestoreConfirm = "Restore";
    public const string BackedUpToast = "Save backed up";
    public const string ResetToast = "Save reset. Backup kept.";
    public const string RestoredToast = "Backup restored";
    public const string NoBackupsTitle = "No backups yet";
    public const string NoBackupsLine = "One is made before every reset, restore and profile switch";
    public const string NoListTitle = "The backups could not be listed";
    public const string DamagedHelp = "This backup is damaged and cannot be restored.";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // Why a backup was made, in the concept's words ("Before launch", "Manual", "Before reset") and the same voice for the reasons it does not show.
    public static string ReasonWords(SaveBackupReason? reason) => reason switch
    {
        SaveBackupReason.Manual => "Manual",
        SaveBackupReason.BeforeRestore => "Before restore",
        SaveBackupReason.BeforeReset => "Before reset",
        SaveBackupReason.BeforeSwitch => "Before switching profile",
        SaveBackupReason.SwitchedTo => "When this profile was switched to",
        SaveBackupReason.BeforeRecover => "Before recovery",
        SaveBackupReason.BeforePlay => "Before launch",
        SaveBackupReason.ProfileDeleted => "Kept when a profile was deleted",
        _ => "Reason not recorded",
    };

    // The concept's row title is the time the backup was made (local time, read from its id).
    public static string BackupTitle(SaveBackupEntry entry) => SavesWording.TimeText(entry.Created);

    // The row line: the reason, and why a damaged backup cannot be restored.
    public static string BackupLine(SaveBackupEntry entry) => entry.Intact ? ReasonWords(entry.Reason) : $"{ReasonWords(entry.Reason)}. Damaged: {entry.Problem}";

    public static string RestoreName(SaveBackupEntry entry) => $"Restore the backup from {BackupTitle(entry)}";

    // The concept's restore sheet: "Your current save is backed up first, then replaced by the backup from <time>."
    public static string RestoreBody(SaveBackupEntry entry) => $"Your current save is backed up first, then replaced by the backup from {BackupTitle(entry)}.";

    // The concept's "<n> kept for this profile".
    public static string KeptCount(int count) => $"{count} kept for this profile";

    // Back up now: the new backup's time, and how many old ones "backups to keep" removed.
    public static (string Line, string? Toast) BackedUp(ActionResult result) => OperationOf(result) is { Backup: SaveBackupEntry backup } done
        ? ($"Save backed up and checked as the backup from {BackupTitle(backup)}.{PrunedSentence(done)}", BackedUpToast)
        : (SavesWording.NoResult, null);

    public static (string Line, string? Toast) WasReset(ActionResult result) => OperationOf(result) is { Backup: SaveBackupEntry backup } done
        ? ($"Save reset: the game will start like a first launch. The save before it is the backup from {BackupTitle(backup)}.{PrunedSentence(done)}", ResetToast)
        : (SavesWording.NoResult, null);

    public static (string Line, string? Toast) Restored(ActionResult result, SaveBackupEntry source) => OperationOf(result) is { Backup: SaveBackupEntry backup } done
        ? ($"The backup from {BackupTitle(source)} is the save now, checked. The save before it is the backup from {BackupTitle(backup)}.{PrunedSentence(done)}", RestoredToast)
        : (SavesWording.NoResult, null);

    private static SaveOperationResult? OperationOf(ActionResult result) => result.Data?.GetValueOrDefault(SavesActions.OperationKey) as SaveOperationResult;

    private static string PrunedSentence(SaveOperationResult done) => done.Pruned.Count switch
    {
        0 => string.Empty,
        1 => " The oldest backup was removed (backups to keep).",
        int count => $" The {count} oldest backups were removed (backups to keep).",
    };

    // ===== 3. RUN: what executes when this file is used =====
    // (none: launcher/App/Screens/SavesBackupsSection.axaml.cs and launcher/App/Screens/SavesScreen.axaml.cs call these)
}
