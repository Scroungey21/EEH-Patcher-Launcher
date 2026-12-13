// FILE: launcher/App/Screens/GameFilesPatchWording.cs
// WHAT: Every sentence of the Game files patch section, as constants and pure functions of the action results: the card's fixed lines, the hash line and patch counts, the step lines of verify, repair, remove-patch and rollback, the elapsed time, Verify's verdict, the status line and toast of each operation, the sheet texts, the interrupted note's label and button name, the title, lines and button help of each backup, and the row of a backup whose record cannot be read.
// ROLE: Screens
// TALKS TO: launcher/App/Screens/GameFilesScreen.axaml, launcher/App/Screens/GameFilesScreen.axaml.cs, launcher/Core/Actions/PatchActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/PatchStatus.cs, launcher/Core/Shapes/PatchState.cs, launcher/Core/Shapes/PatchCounts.cs, launcher/Core/Shapes/PatchOperation.cs, launcher/Core/Shapes/PatchOperationResult.cs, launcher/Core/Shapes/VerifyResult.cs, launcher/Core/Shapes/BackupEntry.cs, launcher/Core/Shapes/BackupKind.cs, launcher/Core/Shapes/PatchJournal.cs
// EDIT HERE: the wording of launcher/App/Screens/GameFilesPatchSection.axaml.cs lives here so the section keeps only layout and interaction; every function is pure (the headless tests call them directly). The interrupted operation's when and what are said once, in the patch reason (PatchStateRules); the note only labels its buttons.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using EEH.Core.Actions;
using EEH.Core.Shapes;

namespace EEH.Launcher.Screens;

public static class GameFilesPatchWording
{
    public const string RemoveTitle = "Remove the offline patch?";
    public const string RemoveBody = "The original game DLL is put back and the helper removed. Saves, mods and backups stay. Without the patch the game cannot reach its dead servers.";
    public const string RollBackTitle = "Roll back the game files?";
    public const string NoBackupsTitle = "No backups yet";
    public const string NoBackupsLine = "One is made before every repair, removal and roll back";
    public const string NoListTitle = "The backups could not be listed";
    public const string NoFolderLine = "Choose the game folder to see its backups.";
    public const string CheckingTitle = "Checking";
    public const string NotCheckedTitle = "Not checked";
    public const string ReadingReason = "Reading the patch state.";
    public const string NoFolderReason = "Choose the game folder to check the offline patch.";
    public const string NoResult = "The operation returned no result.";
    public const string InterruptedLabel = "An operation was interrupted. The offline patch reason below says when, and what it left.";
    public const string CurrentHelp = "These are the files in place now.";
    public const string CurrentNote = "   (the files in place now)";
    public const string VerifiedHelp = "The patch is already applied and verified.";
    public const string RemoveConfirm = "Remove patch";
    public const string RevertModsOption = "Also revert all mods first";
    public const string RemovedHelp = "The original game DLL is already in place.";
    private const string RollBackBody = "The game DLLs go back to the ones saved in \"{0}\". Saves are not touched. You can roll forward again from this list.";
    private const string KeptSentence = " The replaced files are kept as the newest backup.";
    private const int ShortHash = 16;
    private const string TimeFormat = "yyyy-MM-dd HH:mm:ss";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // "Assembly-CSharp 7dea6f83b04b54eb   EEHOffline c445e6ed772199d7": the first 16 hex digits in lower case, as the concept shows them.
    public static string HashLine(PatchStatus status) => $"{AssemblyLabel} {Short(status.LiveSha256, "missing")}   {HelperLabel} {Short(status.HelperSha256, "missing")}";

    // "82 patches: 81 change the game, 1 has no effect (ISS-003)", singular and plural right; failed patches are counted when there are any.
    public static string CountsText(PatchCounts counts)
    {
        string text = $"{counts.Total} patches: {counts.Applied} {(counts.Applied == 1 ? "changes" : "change")} the game";
        if (counts.NoOp > 0)
        {
            text += $", {counts.NoOp} {(counts.NoOp == 1 ? "has" : "have")} no effect (ISS-003)";
        }
        return counts.Failed > 0 ? $"{text}, {counts.Failed} failed" : text;
    }

    public static string Short(string? hash, string absent) => hash is null ? absent : hash[..Math.Min(ShortHash, hash.Length)].ToLowerInvariant();

    public static string NoOriginalHelp => $"There is no {PatchActions.OriginalFileName} to patch.";

    // The interrupted note's Roll back button, for a screen reader: which backup, of which operation.
    public static string InterruptedRollBackName(PatchJournal journal) =>
        $"Roll back to the backup {journal.BackupId} of the {PatchActions.OperationWords(journal.Operation)} that did not finish";

    public static string RollBackBodyFor(string backupTitle) => string.Format(CultureInfo.InvariantCulture, RollBackBody, backupTitle);

    public static string RollBackName(string backupTitle) => $"Roll back to {backupTitle}";

    // "12 s": shown next to the step while an operation runs (verify and repair take 10 s and more on the real game), so the screen visibly moves.
    public static string ElapsedText(int seconds) => $"{seconds} s";

    // The concept's runJob lines, in the real order of the steps (verify and repair patch first, then back up, write and check).
    public static string StepSentence(PatchOperation? kind, string step) => step switch
    {
        PatchActions.PatchingStep => "Rebuilding the patch from the original DLL",
        PatchActions.ComparingStep => "Comparing byte for byte",
        PatchActions.CheckingBackupStep => "Checking the backup's files",
        PatchActions.BackingUpStep => "Backing up current files",
        PatchActions.WritingStep => kind switch
        {
            PatchOperation.RemovePatch => "Putting the original DLL back and removing the helper",
            PatchOperation.Rollback => "Putting the backup's files back",
            _ => "Re-applying the patch from the original DLL",
        },
        PatchActions.VerifyingStep => "Checking the written files byte for byte",
        PatchActions.RestoringStep => "Something failed: putting the files back from the backup just made",
        _ => step,
    };

    public static string StoppedSentence(string problem) => $"The operation stopped: {problem}";

    public static string VerifyOutcome(ActionResult result) =>
        result.Data?.GetValueOrDefault(PatchActions.VerifyKey) is VerifyResult verdict ? VerifySentence(verdict) : "Verify returned no verdict.";

    // "Verified: identical to a fresh patch", or what differs, from the real verdict.
    public static string VerifySentence(VerifyResult verdict)
    {
        var problems = new List<string>();
        if (verdict.Counts is { Failed: > 0 } counts)
        {
            var failed = verdict.Patches.Where(outcome => outcome.Status == PatchActions.FailedStatus).Select(outcome => outcome.Name).Take(3);
            problems.Add($"{counts.Failed} {(counts.Failed == 1 ? "patch" : "patches")} failed ({string.Join(", ", failed)}).");
        }
        if (!verdict.IlValid)
        {
            problems.Add("The fresh patch did not pass the IL check.");
        }
        if (!verdict.PatchedMatchesLive)
        {
            problems.Add(verdict.LiveSha256 is null ? $"{PatchActions.AssemblyFileName} is missing."
                : verdict.LiveSha256 == verdict.OriginalSha256 ? $"{PatchActions.AssemblyFileName} is the original game DLL: the patch is not applied."
                : $"{PatchActions.AssemblyFileName} ({Short(verdict.LiveSha256, "missing")}) differs from a fresh patch ({Short(verdict.FreshSha256, "none")}).");
        }
        if (!verdict.HelperMatchesLive)
        {
            problems.Add(verdict.HelperLiveSha256 is null ? $"{PatchActions.HelperFileName} is missing." : $"{PatchActions.HelperFileName} differs from the helper this launcher ships.");
        }
        return problems.Count == 0 ? "Verified: identical to a fresh patch" : "Not verified. " + string.Join(" ", problems) + (verdict.IlValid && verdict.Counts?.Failed == 0 ? " Repair puts the fresh patch in place." : string.Empty);
    }

    // The status line and the toast of repair, remove-patch and rollback (null toast: none; the concept has none for Repair). Short on purpose: the new
    // backup is the top row of the list just below.
    public static (string Line, string? Toast) OperationOutcome(ActionResult result, PatchOperation kind)
    {
        if (result.Data?.GetValueOrDefault(PatchActions.OperationKey) is not PatchOperationResult done)
        {
            return (NoResult, null);
        }
        // remove-patch's warning (Phase 5): the switch file eeh_flags.json could not be deleted.
        string warning = result.Data?.GetValueOrDefault(PatchActions.WarningKey) is string left ? " " + left : string.Empty;
        if (!done.Changed)
        {
            return (kind == PatchOperation.RemovePatch ? "The patch was not applied: nothing was removed." + warning
                : kind == PatchOperation.Rollback ? "The game files already equal that backup: nothing was changed."
                : "Nothing to repair: the game files already equal a fresh patch of the original.", null);
        }
        string kept = done.Backup is null ? string.Empty : KeptSentence;
        return kind switch
        {
            PatchOperation.RemovePatch => ("Patch removed." + kept + warning, "Patch removed"),
            PatchOperation.Rollback => ("Rolled back and checked byte for byte." + kept, "Rolled back and checked"),
            _ => ("Repaired and verified." + kept, null),
        };
    }

    // "Deploy of 2026-12-05 19:38:35", "Before repair, ...", "Before removing the patch, ...", "Before roll back, ..." (where it rolled back to is the
    // RolledBackToLine under the title, so titles never chain one time inside another).
    public static string BackupTitle(BackupEntry entry)
    {
        string time = TimeOf(entry);
        return entry.Kind == BackupKind.Deploy ? $"Deploy of {time}" : entry.Reason switch
        {
            PatchOperation.Repair => $"Before repair, {time}",
            PatchOperation.RemovePatch => $"Before removing the patch, {time}",
            _ => $"Before roll back, {time}",
        };
    }

    // "Made by rolling back to the deploy of 2026-12-05 19:38:35", for a backup a roll back made; null for every other backup.
    public static string? RolledBackToLine(BackupEntry entry, IReadOnlyList<BackupEntry> all)
    {
        if (entry.Kind == BackupKind.Deploy || entry.Reason != PatchOperation.Rollback)
        {
            return null;
        }
        BackupEntry? target = all.FirstOrDefault(other => other.Id == entry.RolledBackTo);
        string name = target is null ? entry.RolledBackTo ?? "an earlier backup" : $"the {(target.Kind == BackupKind.Deploy ? "deploy" : "backup")} of {TimeOf(target)}";
        return $"Made by rolling back to {name}";
    }

    // "Applied and verified   Assembly-CSharp 7dea6f83b04b54eb   EEHOffline c445e6ed772199d7" (absent when the backup recorded no helper).
    public static string BackupLine(BackupEntry entry)
    {
        string? assembly = entry.Files.FirstOrDefault(file => file.Name == PatchActions.AssemblyFileName && file.Present)?.Sha256;
        string? helper = entry.Files.FirstOrDefault(file => file.Name == PatchActions.HelperFileName && file.Present)?.Sha256;
        string state = entry.AssemblyState is PatchState known ? GameFilesScreen.TitleOf(known) : "State unknown";
        return $"{state}   {AssemblyLabel} {Short(assembly, "absent")}   {HelperLabel} {Short(helper, "absent")}";
    }

    // The row of a launcher backup folder whose backup.json cannot be read (BACKUP_DAMAGED on roll back): shown, never offered.
    public static (string Title, string Line) UnreadableBackup(string id) =>
        ($"Backup {id} cannot be read", "Its record (backup.json) is missing or damaged, so it cannot be rolled back to. Its folder is kept as it is.");

    private static string TimeOf(BackupEntry entry) => entry.Created.ToString(TimeFormat, CultureInfo.InvariantCulture);

    private static string AssemblyLabel => PatchActions.AssemblyNameOf(PatchActions.AssemblyFileName);

    private static string HelperLabel => PatchActions.AssemblyNameOf(PatchActions.HelperFileName);

    // ===== 3. RUN: what executes when this file is used =====
    // (none: launcher/App/Screens/GameFilesPatchSection.axaml.cs calls these)
}
