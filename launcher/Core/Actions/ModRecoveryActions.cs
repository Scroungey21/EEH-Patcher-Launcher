// FILE: launcher/Core/Actions/ModRecoveryActions.cs
// WHAT: The game half of recovery after a crashed mod run (Phase 6, BUILD_PROMPT 6.5, critique C1; split out of ModReconcileActions in the fix stage): the journal's and every unfinished entry's temporary file removed, each "writing" entry settled from the live file, and the end of a run or a recovery, where an original blob is deleted only when no entry references it and its path was proved to hold those bytes again (critique C1.3, review finding 24). With no record that reads, nothing but a temporary file is touched.
// ROLE: Actions
// TALKS TO: launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/DeployedFile.cs, launcher/Core/Shapes/DeployedRecord.cs, launcher/Core/Shapes/DeployedState.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/ModJournal.cs, launcher/Core/Shapes/ModLiveFile.cs, launcher/Core/Shapes/ModRun.cs, launcher/Core/Rules/BackupRules.cs, launcher/Core/Rules/HashRules.cs, launcher/Core/Rules/ModRecordRules.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/ModBackupConnection.cs, launcher/Core/Connections/ModGameFileConnection.cs, launcher/Core/Connections/ModRecordConnection.cs, launcher/Core/Actions/ModPlanActions.cs, launcher/Core/Actions/ModStoreActions.cs, launcher/Core/Shapes/Install.cs
// EDIT HERE: which blobs a recovery may delete are Settled and JournalFreed; the end of every run and recovery is DeleteUnreferenced.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

internal static class ModRecoveryActions
{
    private const string RecordMessage = "The launcher's record of deployed mods could not be written. An unfinished mod operation could not be finished. Nothing was changed.";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The originals given that the record does not reference are deleted (each caller proved its path holds those bytes again), then the journal (the
    // run or the recovery is over). Never called without a record that reads: with none, every blob would look unreferenced.
    internal static void DeleteUnreferenced(IEnumerable<string> hashes, DeployedRecord record)
    {
        IReadOnlySet<string> referenced = ModRecordRules.ReferencedOriginals(record);
        foreach (string hash in hashes.Distinct(StringComparer.OrdinalIgnoreCase).Where(hash => !referenced.Contains(hash)))
        {
            ModBackupConnection.DeleteBlob(hash);
        }
        ModRecordConnection.DeleteJournal();
    }

    // The game half of recovery (mod-apply, Play, remove-patch, resolve; never the store-only operations, critique L2). Nothing is touched while
    // deployed.json or operation.json cannot be used (the caller refuses next) or the record belongs to another install. With no record (lost, set
    // aside) only the journal's temporary file goes: the journal and every blob stay for the rebuild. Null, or MOD_APPLY_FAILED when the settled
    // record cannot be written.
    internal static ActionResult? Recover(ModRun run)
    {
        (ModJournal? journal, bool journalUnreadable) = ModStoreActions.ReadJournal();
        (DeployedRecord? record, bool unreadable) = ModStoreActions.ReadRecord();
        bool writing = record?.Files.Any(file => file.State == DeployedState.Writing) == true;
        bool otherInstall = record is { InstallFolder: { } folder, Files.Count: > 0 }
            && !BackupRules.SameFolder(FileSystemConnection.FinalPath(folder), FileSystemConnection.FinalPath(run.Install));
        if (journalUnreadable || unreadable || otherInstall || (journal is null && !writing))
        {
            return null;
        }
        RemoveTemporaries(run, journal, record);
        if (record is null)
        {
            DataFolderConnection.AppendLogLine($"ModRecoveryActions.Recover: {run.Install}: an interrupted {journal!.Operation} has no record; the journal and every original are kept");
            return null;
        }
        (DeployedRecord? settled, HashSet<string> freed) = Settled(run, record);
        if (settled is not null && !ModRecordConnection.WriteRecord(settled))
        {
            return ActionResult.Failure(ErrorCode.ModApplyFailed, RecordMessage);
        }
        freed.UnionWith(JournalFreed(run, journal));
        DeleteUnreferenced(freed, settled ?? record);
        DataFolderConnection.AppendLogLine($"ModRecoveryActions.Recover: {run.Install}: finished an interrupted {journal?.Operation.ToString() ?? "mod write"}");
        return null;
    }

    // The .eeh-writing file of the journal's pending write and of every "writing" entry (none of them is ever a finished file).
    private static void RemoveTemporaries(ModRun run, ModJournal? journal, DeployedRecord? record)
    {
        IEnumerable<string> paths = (record?.Files.Where(file => file.State == DeployedState.Writing).Select(file => file.Path) ?? [])
            .Concat(journal?.Pending is { } pending ? [pending.Path] : []);
        foreach (string path in paths.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            ModGameFileConnection.RemoveTemporary(run.Install, path);
        }
    }

    // What the journal itself names (critique C1.3, review finding 33): the originals the run had already freed (each restore was hash-checked), and
    // the pending step's capture or restored original when its path holds those bytes now (the capture is then a second copy of live bytes; the
    // restore finished). DeleteUnreferenced keeps any an entry references.
    private static IEnumerable<string> JournalFreed(ModRun run, ModJournal? journal)
    {
        IEnumerable<string> freed = journal?.Freed ?? [];
        if (journal?.Pending is not { } pending)
        {
            return freed;
        }
        ModLiveFile live = ModPlanActions.LiveOf(run.Install, pending.Path);
        string? hash = live.Readable && live.Present ? live.Sha256 : null;
        return freed.Concat(new[] { pending.Captured, pending.Restores }.OfType<string>().Where(original => HashRules.Same(hash, original)));
    }

    // The record with every "writing" entry settled (null when nothing changed), and the originals whose path proved to hold them again.
    private static (DeployedRecord? Record, HashSet<string> Freed) Settled(ModRun run, DeployedRecord record)
    {
        var freed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        DeployedRecord settled = record;
        foreach (DeployedFile entry in record.Files.Where(file => file.State == DeployedState.Writing))
        {
            ModLiveFile live = ModPlanActions.LiveOf(run.Install, entry.Path);
            DeployedFile? after = ModRecordRules.Recover(entry, live);
            if (after is null && entry.Original is { Present: true, Sha256: { } original })
            {
                freed.Add(original);
            }
            settled = after == entry ? settled : ModRecordRules.WithEntry(settled, entry.Path, after);
        }
        return (ReferenceEquals(settled, record) ? null : settled, freed);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/ModReconcileActions.cs, launcher/Core/Actions/ModApplyActions.cs and launcher/Core/Actions/ModRecordActions.cs)
}
