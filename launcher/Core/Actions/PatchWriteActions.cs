// FILE: launcher/Core/Actions/PatchWriteActions.cs
// WHAT: The shared write sequence of repair, remove-patch and rollback (BUILD_PROMPT 6.2, 6.4, 6.5), internal with no CLI command of its own: the game-running guard, the operation locks (the data folder's and the install's), the journal (an earlier unfinished operation's journal is written back when this one leaves the files as they were), the backup of the live patch files, writing the target files, checking them, and putting the backup back on any failure.
// ROLE: Actions
// TALKS TO: launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/BackupEntry.cs, launcher/Core/Shapes/BackupFile.cs, launcher/Core/Shapes/BackupManifest.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/FileChange.cs, launcher/Core/Shapes/Install.cs, launcher/Core/Shapes/PatchEvidence.cs, launcher/Core/Shapes/PatchJournal.cs, launcher/Core/Shapes/PatchOperation.cs, launcher/Core/Shapes/PatchOperationResult.cs, launcher/Core/Shapes/PatchWriteTarget.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Rules/BackupRules.cs, launcher/Core/Rules/HashRules.cs, launcher/Core/Rules/PatchStateRules.cs, launcher/Core/Rules/PatchOperationRules.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/GameBackupConnection.cs, launcher/Core/Connections/GameFolderConnection.cs, launcher/Core/Connections/GameProcessConnection.cs, launcher/Core/Connections/PatchFolderConnection.cs, launcher/Core/Connections/ProcessJobConnection.cs, launcher/Core/Actions/BackupActions.cs
// EDIT HERE: the order of the steps is Guarded (guards, lock, journal) and WriteFiles (back up, write, check, restore); the sentences are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

internal static class PatchWriteActions
{
    private const int FileCount = 2;
    private const string GameRunningMessage = "Close the game first: epic.exe is running from {0}. Nothing was changed.";
    // The one OPERATION_IN_PROGRESS sentence of the game-folder locks (the data folder's operation lock, the install's lock, the game-session lock):
    // repair, remove patch and roll back here, the ReShade switch (LaunchOptionsActions) and Play (PlayActions) share it.
    internal const string InstallBusyMessage = "Another repair, remove patch, roll back, ReShade switch or game session is running; wait for it to finish. Nothing was changed.";
    private const string JournalMessage = "The operation journal could not be written in {0}; nothing was changed.";
    private const string BackupMessage = "The backup of the game files could not be written, or did not read back with the right hashes, in {0}. Nothing in the game was changed.";
    private const string UnreadableMessage = "{0} cannot be read, so it cannot be backed up. Nothing in the game was changed.";

    // What an operation carries while it runs: the install, the evidence read at its start (the .orig hash, for the backup's state words), progress and the guard.
    // Nested on purpose (launcher/DECISIONS.md, Phase 2 fix): it carries the progress sink and the game-running test, so it is not data for Shapes; only
    // PatchWriteActions.ContextOf makes one (PatchActions and BackupActions call it).
    internal sealed record OperationContext(
        Install Install, PatchEvidence Evidence, string? ProofOverride, IProgress<ProgressLine>? Progress, Func<string, bool> GameRunning);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The one way to make an OperationContext: the evidence read at the start, progress, and the game-running test (the given seam in tests, else the game
    // process connection).
    internal static OperationContext ContextOf(
        Install install, PatchEvidence evidence, string? proofOverride, IProgress<ProgressLine>? progress, Func<string, bool>? gameRunning)
    {
        return new OperationContext(install, evidence, proofOverride, progress, gameRunning ?? (folder => GameProcessConnection.IsRunningFrom(folder)));
    }

    internal static ActionResult GameRunningFailure(Install install)
    {
        return ActionResult.Failure(ErrorCode.GameRunning, string.Format(GameRunningMessage, install.Folder));
    }

    // Runs work under the guards (launcher/DECISIONS.md, Phase 2 interrupted operations): GAME_RUNNING, the data folder's lock and the install's own lock
    // (OPERATION_IN_PROGRESS), left-overs of an interrupted run removed, the journal written. work returns its result and whether its journal must stay
    // (files not put back); otherwise the journal that was there before is written back unless this operation succeeded on its install (LeaveJournal).
    internal static ActionResult Guarded(
        OperationContext context, PatchOperation operation, string firstStep, Func<PatchJournal, (ActionResult Result, bool KeepJournal)> work)
    {
        Install install = context.Install;
        if (context.GameRunning(install.Folder))
        {
            return GameRunningFailure(install);
        }
        string installFinal = FileSystemConnection.FinalPath(install.Folder);
        using IDisposable? held = PatchFolderConnection.LockOperation();
        using IDisposable? installHeld = held is null ? null : PatchFolderConnection.LockInstall(installFinal);
        if (held is null || installHeld is null)
        {
            return ActionResult.Failure(ErrorCode.OperationInProgress, InstallBusyMessage);
        }
        (PatchJournal? prior, bool priorIsThisInstall) = ClearLeftovers(install, installFinal);
        var journal = new PatchJournal(operation, install.Folder, null, firstStep, DateTimeOffset.UtcNow, ProcessJobConnection.CurrentProcessId, []);
        if (!PatchFolderConnection.WriteJournal(journal))
        {
            return ActionResult.Failure(ErrorCode.Internal, string.Format(JournalMessage, PatchFolderConnection.Folder));
        }
        (ActionResult result, bool keepJournal) = work(journal);
        LeaveJournal(keepJournal ? journal : null, PatchOperationRules.JournalToRestore(prior, priorIsThisInstall, result.Ok), prior);
        string words = PatchStateRules.OperationWords(operation);
        DataFolderConnection.AppendLogLine(
            $"PatchWriteActions.Guarded: {words} on {install.Folder}: {(result.Ok ? "ok" : $"{result.Error!.Code}: {result.Error.Message}")}{(keepJournal ? " (journal kept)" : string.Empty)}");
        return result;
    }

    // An interrupted operation of this install may have left .eeh-writing files and a .writing backup. Returns the journal that was there (any install) and
    // whether it is this install's, so it can be written back when this operation leaves the files as they were.
    private static (PatchJournal? Prior, bool PriorIsThisInstall) ClearLeftovers(Install install, string installFinal)
    {
        PatchJournal? prior = PatchFolderConnection.ReadJournal();
        bool ours = prior is not null && BackupRules.SameFolder(FileSystemConnection.FinalPath(prior.InstallFolder), installFinal);
        GameFolderConnection.RemoveTemporaryFiles(install.Folder);
        GameBackupConnection.RemoveStaleWriting();
        return (prior, ours);
    }

    // kept: this operation's journal stays (its files were not put back). Otherwise restore (the earlier journal) is written back, or the journal is deleted.
    private static void LeaveJournal(PatchJournal? kept, PatchJournal? restore, PatchJournal? prior)
    {
        if (kept is not null)
        {
            if (prior is not null)
            {
                DataFolderConnection.AppendLogLine($"PatchWriteActions: the journal of an unfinished {PatchStateRules.OperationWords(prior.Operation)} on {prior.InstallFolder} (backup {prior.BackupId ?? "none"}) was replaced by this operation's");
            }
            return;
        }
        bool done = restore is null ? PatchFolderConnection.DeleteJournal() : PatchFolderConnection.WriteJournal(restore);
        if (restore is not null)
        {
            DataFolderConnection.AppendLogLine($"PatchWriteActions: kept the journal of the unfinished {PatchStateRules.OperationWords(restore.Operation)} on {restore.InstallFolder}{(done ? string.Empty : " (it could not be written back)")}");
        }
    }

    // The two patch files as they are now, Assembly-CSharp.dll first.
    internal static IReadOnlyList<BackupFile> LiveFiles(Install install)
    {
        return GameFolderConnection.PatchFilePaths.Select(path => GameFolderConnection.DescribePatchFile(install.Folder, path)).ToList();
    }

    // Backs up the live patch files, puts the targets in place, checks every file and the .orig, and puts the backup back on any failure. Changed false
    // (no backup, nothing written) when the live files already are the targets. KeepJournal is true only when the files could not be put back.
    internal static (PatchOperationResult? Operation, ActionResult? Failure, bool KeepJournal) WriteFiles(
        OperationContext context, PatchJournal journal, IReadOnlyList<PatchWriteTarget> targets, string? rolledBackTo)
    {
        IReadOnlyList<BackupFile> live = LiveFiles(context.Install);
        IReadOnlyList<FileChange> changes = BackupRules.FilesToWrite(targets.Select(AsFile).ToList(), live);
        if (!changes.Any(BackupRules.Changes))
        {
            return (new PatchOperationResult(journal.Operation, false, null, changes, rolledBackTo), null, false);
        }
        (BackupManifest? manifest, string? folder, ActionResult? backupFailure) = BackUp(context, journal, live, rolledBackTo);
        ActionResult? stop = backupFailure ?? (context.GameRunning(context.Install.Folder) ? GameRunningFailure(context.Install) : null);
        if (stop is not null)
        {
            return (null, stop, false);
        }
        journal = journal with { BackupId = manifest!.Id, Step = PatchOperationRules.Writing, TemporaryFiles = TemporaryFiles(targets, changes) };
        PatchFolderConnection.WriteJournal(journal);
        string? writeProblem = Write(context, targets, changes);
        string? checkProblem = writeProblem is null ? Check(context, journal, targets) : null;
        if (writeProblem is null && checkProblem is null)
        {
            BackupEntry entry = BackupActions.EntryOf(manifest.Id, manifest, folder!, manifest.Files, context.Evidence, context.ProofOverride);
            return (new PatchOperationResult(journal.Operation, true, entry, changes, rolledBackTo), null, false);
        }
        bool restored = Restore(context, journal, manifest);
        ErrorCode code = writeProblem is not null ? ErrorCode.GameWriteFailed : ErrorCode.VerifyMismatch;
        return (null, ActionResult.Failure(code, PatchOperationRules.FailureSentence(writeProblem ?? checkProblem!, manifest.Id, restored)), !restored);
    }

    private static BackupFile AsFile(PatchWriteTarget target)
    {
        return new BackupFile(GameFolderConnection.FileNameOf(target.GamePath), target.Sha256 is not null, null, target.Sha256);
    }

    private static IReadOnlyList<string> TemporaryFiles(IReadOnlyList<PatchWriteTarget> targets, IReadOnlyList<FileChange> changes)
    {
        return targets.Where((target, index) => target.SourcePath is not null && BackupRules.Changes(changes[index]))
            .Select(target => GameFolderConnection.TemporaryPathOf(target.GamePath))
            .ToList();
    }

    // Step 1 of every write: the backup, written and checked (GameBackupConnection.Create) before any game file is touched; BACKUP_FAILED otherwise.
    private static (BackupManifest? Manifest, string? Folder, ActionResult? Failure) BackUp(
        OperationContext context, PatchJournal journal, IReadOnlyList<BackupFile> live, string? rolledBackTo)
    {
        Report(context, PatchOperationRules.BackingUp, 0);
        BackupFile? unreadable = live.FirstOrDefault(file => file.Present && file.Sha256 is null);
        if (unreadable is not null)
        {
            return (null, null, ActionResult.Failure(ErrorCode.BackupFailed, string.Format(UnreadableMessage, unreadable.Name)));
        }
        PatchFolderConnection.WriteJournal(journal with { Step = PatchOperationRules.BackingUp });
        string id = BackupRules.NewId(GameBackupConnection.TakenIds(), DateTime.Now);
        var manifest = new BackupManifest(id, DateTimeOffset.UtcNow, journal.Operation, rolledBackTo, context.Install.Folder, context.Evidence.OriginalSha256, live);
        string? folder = GameBackupConnection.Create(manifest, context.Install.Folder);
        if (folder is null)
        {
            return (null, null, ActionResult.Failure(ErrorCode.BackupFailed, string.Format(BackupMessage, GameBackupConnection.BackupRoot)));
        }
        Report(context, PatchOperationRules.BackingUp, FileCount);
        return (manifest, folder, null);
    }

    // Writes or removes each file that changes; the first refusal, in plain words, or null.
    private static string? Write(OperationContext context, IReadOnlyList<PatchWriteTarget> targets, IReadOnlyList<FileChange> changes)
    {
        Report(context, PatchOperationRules.Writing, 0);
        for (int index = 0; index < targets.Count; index++)
        {
            PatchWriteTarget target = targets[index];
            if (!BackupRules.Changes(changes[index]))
            {
                continue;
            }
            bool done = target.SourcePath is null
                ? GameFolderConnection.RemovePatchFile(context.Install.Folder, target.GamePath)
                : GameFolderConnection.ReplacePatchFile(context.Install.Folder, target.GamePath, target.SourcePath);
            if (!done)
            {
                return $"{GameFolderConnection.FileNameOf(target.GamePath)} could not be {(target.SourcePath is null ? "removed" : "written")}.";
            }
        }
        Report(context, PatchOperationRules.Writing, FileCount);
        return null;
    }

    // Every target file has its hash (or is absent) and the .orig still has the hash it had at the start; the first difference, or null.
    private static string? Check(OperationContext context, PatchJournal journal, IReadOnlyList<PatchWriteTarget> targets)
    {
        PatchFolderConnection.WriteJournal(journal with { Step = PatchOperationRules.Verifying });
        Report(context, PatchOperationRules.Verifying, 0);
        IReadOnlyList<BackupFile> now = LiveFiles(context.Install);
        foreach (PatchWriteTarget target in targets)
        {
            BackupFile actual = now.First(file => file.Name == GameFolderConnection.FileNameOf(target.GamePath));
            bool right = target.Sha256 is null ? !actual.Present : HashRules.Same(actual.Sha256, target.Sha256);
            if (!right)
            {
                return $"{actual.Name} does not have the hash it was written with.";
            }
        }
        string? original = GameFolderConnection.Sha256OfGameFile(context.Install.Folder, GameFolderConnection.OriginalAssemblyPath);
        if (!string.Equals(original, context.Evidence.OriginalSha256, StringComparison.OrdinalIgnoreCase))
        {
            return "Assembly-CSharp.dll.orig does not have the hash it had before.";
        }
        Report(context, PatchOperationRules.Verifying, FileCount);
        return null;
    }

    // Puts back each file whose hash differs from the backup just taken (a file that never changed is left alone), then checks all of them.
    private static bool Restore(OperationContext context, PatchJournal journal, BackupManifest manifest)
    {
        PatchFolderConnection.WriteJournal(journal with { Step = PatchOperationRules.Restoring });
        Report(context, PatchOperationRules.Restoring, 0);
        string install = context.Install.Folder;
        foreach (BackupFile saved in manifest.Files)
        {
            string gamePath = GameFolderConnection.PatchFilePathOf(saved.Name)!;
            if (Matches(saved, GameFolderConnection.DescribePatchFile(install, gamePath)))
            {
                continue;
            }
            _ = saved.Present
                ? GameFolderConnection.ReplacePatchFile(install, gamePath, GameBackupConnection.FilePath(manifest.Id, saved.Name))
                : GameFolderConnection.RemovePatchFile(install, gamePath);
        }
        bool restored = manifest.Files.All(saved => Matches(saved, GameFolderConnection.DescribePatchFile(install, GameFolderConnection.PatchFilePathOf(saved.Name)!)));
        Report(context, PatchOperationRules.Restoring, FileCount);
        return restored;
    }

    private static bool Matches(BackupFile saved, BackupFile current)
    {
        return saved.Present == current.Present && (!saved.Present || HashRules.Same(saved.Sha256, current.Sha256));
    }

    private static void Report(OperationContext context, string step, int done)
    {
        context.Progress?.Report(new ProgressLine(step, done, FileCount));
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/PatchActions.cs and launcher/Core/Actions/BackupActions.cs)
}
