// FILE: launcher/Core/Actions/ReshadeWriteActions.cs
// WHAT: The shared game-write sequence of the optional ReShade add-on (2026-12-13), internal with no CLI command of its own: the guards (GAME_RUNNING for this install, the install's lock that Play holds for a whole session, the mods lock because reshade-preset mods may write reshade-shaders\), the recovery of an interrupted operation (its journal rolled back first), and one plan applied: the replaced files' bytes kept in the work folder and hashed, the journal written durably (with the record as it was), each file written through the game-file gate (a temporary file, flushed, its hash checked before the move) or deleted only while it still holds the expected bytes, and on any failure every changed file and the record put back.
// ROLE: Actions
// TALKS TO: launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/Install.cs, launcher/Core/Shapes/ReshadeJournal.cs, launcher/Core/Shapes/ReshadeJournalEntry.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/ModGameFileConnection.cs, launcher/Core/Connections/ModRecordConnection.cs, launcher/Core/Connections/PatchFolderConnection.cs, launcher/Core/Connections/ReshadeStoreConnection.cs, launcher/Core/Actions/PatchWriteActions.cs, launcher/Core/Actions/ModStoreActions.cs
// EDIT HERE: the sentences are the constants in SETUP; the order of a write is Apply (keep, journal, write, roll back on failure).

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

internal static class ReshadeWriteActions
{
    private const string KeptPrefix = "kept-";
    private const string KeepMessage = "{0} could not be kept before it is replaced (it is locked, changed or unreadable). Nothing in the game folder was changed.";
    private const string JournalMessage = "The launcher could not write its journal in {0}. Nothing in the game folder was changed.";
    private const string RolledBackMessage = "{0} could not be written ({1}). Every file this operation changed was put back as it was.";
    private const string NotRolledBackMessage = "{0} could not be written ({1}). These files could NOT be put back: {2}. The journal stays, so the next ReShade operation tries again.";
    private const string InterruptedMessage = "An earlier ReShade operation was interrupted and could not be undone: {0}. The launcher changes nothing until it can; see launcher.log.";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // work under the guards, in order: GAME_RUNNING (this install), OPERATION_IN_PROGRESS (the install's lock, then the mods lock), an interrupted
    // operation rolled back (RESHADE_WRITE_FAILED when it cannot be), then work. The caller holds reshade\operation.lock; keep is
    // the caller's own work folder (its downloads), which the sweep of old work folders leaves.
    // An interrupted operation of another game folder (its journal names that folder) is rolled back there, so that folder gets the same guards: its
    // game not running and its install lock held too.
    internal static ActionResult Locked(Install install, Func<string, bool> gameRunning, string? keep, Func<ActionResult> work)
    {
        string? other = OtherFolderOf(install.Folder);
        if (gameRunning(install.Folder) || (other is not null && gameRunning(other)))
        {
            return PatchWriteActions.GameRunningFailure(install);
        }
        using IDisposable? held = PatchFolderConnection.LockInstall(FileSystemConnection.FinalPath(install.Folder));
        using IDisposable? otherHeld = held is null || other is null ? null : PatchFolderConnection.LockInstall(FileSystemConnection.FinalPath(other));
        using IDisposable? mods = held is null || (other is not null && otherHeld is null) ? null : ModRecordConnection.LockOperation();
        if (held is null || mods is null)
        {
            return held is null || (other is not null && otherHeld is null) ? ActionResult.Failure(ErrorCode.OperationInProgress, PatchWriteActions.InstallBusyMessage) : ModStoreActions.BusyFailure();
        }
        return Recover(keep) ?? work();
    }

    // The game folder an interrupted operation's journal names when it is not this one (resolved through junctions, case ignored); else null.
    private static string? OtherFolderOf(string installFolder)
    {
        ReshadeJournal? journal = ReshadeStoreConnection.JournalExists() ? ReshadeStoreConnection.ReadJournal() : null;
        bool same = journal is null || string.Equals(FileSystemConnection.FinalPath(journal.GameFolder).TrimEnd('\\'), FileSystemConnection.FinalPath(installFolder).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        return same ? null : journal!.GameFolder;
    }

    // An interrupted operation (reshade\operation.json there) rolled back and every work folder but keep removed; null when there was none or it was undone.
    internal static ActionResult? Recover(string? keep)
    {
        if (!ReshadeStoreConnection.JournalExists())
        {
            ReshadeStoreConnection.SweepWork(keep);
            return null;
        }
        ReshadeJournal? journal = ReshadeStoreConnection.ReadJournal();
        IReadOnlyList<string> left = journal is null ? ["reshade\\operation.json does not read"] : Rollback(journal);
        left = journal is not null && left.Count == 0 && !RestoreRecord(journal) ? ["reshade\\installed.json"] : left;
        DataFolderConnection.AppendLogLine($"ReshadeWriteActions.Recover: {(left.Count == 0 ? "the interrupted operation was rolled back" : "could not roll back: " + string.Join(", ", left))}");
        if (left.Count > 0)
        {
            return ActionResult.Failure(ErrorCode.ReshadeWriteFailed, string.Format(InterruptedMessage, string.Join(", ", left)));
        }
        ReshadeStoreConnection.DeleteJournal();
        ReshadeStoreConnection.SweepWork(keep);
        return null;
    }

    // One plan applied (the caller holds every lock): the replaced files kept, the journal written, then each step; sourceOf gives the full path of
    // the bytes a write step puts in place. afterStep is the test seam (it may throw to stand for a crash after that step). Null when done.
    internal static ActionResult? Apply(Install install, string operation, string work, IReadOnlyList<ReshadeJournalEntry> steps, Func<string, string> sourceOf,
        Action<int>? afterStep)
    {
        (IReadOnlyList<ReshadeJournalEntry>? kept, string? keepProblem) = KeepReplaced(install.Folder, work, steps);
        if (kept is null)
        {
            return ActionResult.Failure(ErrorCode.ReshadeWriteFailed, string.Format(KeepMessage, keepProblem));
        }
        var journal = new ReshadeJournal(install.Folder, operation, DateTimeOffset.UtcNow, work, kept, ReshadeStoreConnection.ReadRecord());
        if (!ReshadeStoreConnection.WriteJournal(journal))
        {
            return ActionResult.Failure(ErrorCode.ReshadeWriteFailed, string.Format(JournalMessage, ReshadeStoreConnection.Folder));
        }
        for (int index = 0; index < kept.Count; index++)
        {
            ReshadeJournalEntry step = kept[index];
            string? problem = step.Sha256 is null ? ModGameFileConnection.Delete(install.Folder, step.Path, step.PreviousSha256)
                : ModGameFileConnection.Write(install.Folder, step.Path, sourceOf(step.Path), step.Sha256, step.PreviousSha256, null);
            if (problem is not null)
            {
                return Failed(journal, step.Path, problem);
            }
            afterStep?.Invoke(index);
        }
        return null;
    }

    // Every step that replaces or deletes a file gets that file's bytes kept as work\kept-<n>, hashed and compared with the plan's reading.
    private static (IReadOnlyList<ReshadeJournalEntry>? Steps, string? Problem) KeepReplaced(string install, string work, IReadOnlyList<ReshadeJournalEntry> steps)
    {
        var kept = new List<ReshadeJournalEntry>();
        for (int index = 0; index < steps.Count; index++)
        {
            ReshadeJournalEntry step = steps[index];
            if (step.PreviousSha256 is null)
            {
                kept.Add(step);
                continue;
            }
            string name = KeptPrefix + index;
            string? sha256 = ReshadeStoreConnection.KeepGameFile(install, step.Path, ReshadeStoreConnection.WorkFile(work, name));
            if (!string.Equals(sha256, step.PreviousSha256, StringComparison.OrdinalIgnoreCase))
            {
                return (null, step.Path);
            }
            kept.Add(step with { Kept = name });
        }
        return (kept, null);
    }

    private static ActionResult Failed(ReshadeJournal journal, string path, string problem)
    {
        IReadOnlyList<string> left = Rollback(journal);
        left = left.Count == 0 && !RestoreRecord(journal) ? ["reshade\\installed.json"] : left;
        DataFolderConnection.AppendLogLine($"ReshadeWriteActions.Apply: {path}: {problem}; rollback {(left.Count == 0 ? "complete" : "left " + string.Join(", ", left))}");
        if (left.Count > 0)
        {
            return ActionResult.Failure(ErrorCode.ReshadeWriteFailed, string.Format(NotRolledBackMessage, path, problem.TrimEnd('.'), string.Join(", ", left)));
        }
        ReshadeStoreConnection.DeleteJournal();
        return ActionResult.Failure(ErrorCode.ReshadeWriteFailed, string.Format(RolledBackMessage, path, problem.TrimEnd('.')));
    }

    // Each journal entry put back, last first: a file that holds what the step wrote (or is gone after a delete) gets its kept bytes again or is
    // deleted when it was absent before; one that already holds the old bytes is left; anything else is named (never overwritten). Returns those names.
    internal static IReadOnlyList<string> Rollback(ReshadeJournal journal)
    {
        var left = new List<string>();
        foreach (ReshadeJournalEntry entry in journal.Entries.Reverse())
        {
            ModGameFileConnection.RemoveTemporary(journal.GameFolder, entry.Path);
            (bool present, string? now, _, bool readable, _) = ModGameFileConnection.Read(journal.GameFolder, entry.Path);
            string? current = present ? now : null;
            if (!readable || Same(current, entry.PreviousSha256))
            {
                left.AddRange(readable ? [] : [entry.Path]);
                continue;
            }
            bool written = entry.Sha256 is null ? current is null : Same(current, entry.Sha256);
            string? problem = !written ? "it was changed by something else"
                : entry.PreviousSha256 is null ? ModGameFileConnection.Delete(journal.GameFolder, entry.Path, current)
                : ModGameFileConnection.Write(journal.GameFolder, entry.Path, ReshadeStoreConnection.WorkFile(journal.WorkFolder, entry.Kept!), entry.PreviousSha256, current, null);
            if (problem is not null)
            {
                DataFolderConnection.AppendLogLine($"ReshadeWriteActions.Rollback: {entry.Path}: {problem}");
                left.Add(entry.Path);
            }
        }
        return left;
    }

    // The record as the journal found it written back (or deleted when there was none), so it describes the files the rollback put back.
    private static bool RestoreRecord(ReshadeJournal journal) =>
        journal.PreviousRecord is { } previous ? ReshadeStoreConnection.WriteRecord(previous) : ReshadeStoreConnection.DeleteRecord();

    private static bool Same(string? first, string? second) => first is null ? second is null : second is not null && string.Equals(first, second, StringComparison.OrdinalIgnoreCase);

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/ReshadeInstallActions.cs and launcher/Core/Actions/ReshadeActions.cs)
}
