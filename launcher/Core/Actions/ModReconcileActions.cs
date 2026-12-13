// FILE: launcher/Core/Actions/ModReconcileActions.cs
// WHAT: Runs a reconcile plan in the game folder (Phase 6, BUILD_PROMPT 5.4, 6.2, 6.5; critique C1, H4, M5): per step the game file re-checked, the journal's pending write, the original kept and indexed, bytes no store holds set aside, the deployed entry flushed as "writing", the file written through the gate (hash checked before the move), re-hashed, and the final entry written; a failure rolls this run's finished steps back newest first to the bytes each path held before; originals freed by a checked restore are deleted only at the end and only when no entry references them, and copies kept only for the rollback go with them. The recovery after a crash is launcher/Core/Actions/ModRecoveryActions.cs (split out in the fix stage).
// ROLE: Actions
// TALKS TO: launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/DeployedFile.cs, launcher/Core/Shapes/DeployedOriginal.cs, launcher/Core/Shapes/DeployedOwner.cs, launcher/Core/Shapes/DeployedRecord.cs, launcher/Core/Shapes/DeployedState.cs, launcher/Core/Shapes/DisplacedEntry.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/ModByteSource.cs, launcher/Core/Shapes/ModJournal.cs, launcher/Core/Shapes/ModLiveFile.cs, launcher/Core/Shapes/ModOperationResult.cs, launcher/Core/Shapes/ModPendingWrite.cs, launcher/Core/Shapes/ModPlan.cs, launcher/Core/Shapes/ModPlanAction.cs, launcher/Core/Shapes/ModPlanStep.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Shapes/ModRun.cs, launcher/Core/Rules/HashRules.cs, launcher/Core/Rules/ModPathRules.cs, launcher/Core/Rules/ModPlanRules.cs, launcher/Core/Rules/ModRecordRules.cs, launcher/Core/Rules/ModRules.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/ModBackupConnection.cs, launcher/Core/Connections/ModGameFileConnection.cs, launcher/Core/Connections/ModRecordConnection.cs, launcher/Core/Connections/ModStoreConnection.cs, launcher/Core/Connections/ProcessJobConnection.cs, launcher/Core/Actions/ModPlanActions.cs, launcher/Core/Actions/ModRecoveryActions.cs, launcher/Core/Shapes/Install.cs
// EDIT HERE: the write order of one step is RunStep then WriteOne; the kill points a test may stop at are the strings given to Kill; the sentences are in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

internal static class ModReconcileActions
{
    public const string ApplyingStep = "applying-mods";
    public const string CapturingStep = "capturing-original";
    public const string RollbackPrefix = "rollback-";
    private const string GameStartedMessage = "The game started while the mods were being applied.";
    private const string ChangedMessage = "{0} changed after it was checked (another program wrote it, or it is in use).";
    private const string WriteMessage = "{0} could not be written: {1}.";
    private const string VerifyMessage = "{0} does not hold the expected bytes after the write.";
    private const string RecordMessage = "The launcher's record of deployed mods could not be written.";
    private const string JournalMessage = "The journal of the mod operation could not be written.";
    private const string CaptureMessage = "The original of {0} could not be kept: {1}.";
    private const string IndexMessage = "The index of kept originals could not be written.";
    private const string DisplaceMessage = "{0} could not be set aside: {1}.";
    private const string MissingSourceMessage = "The bytes for {0} are missing ({1}), so nothing was written for it.";
    private const string RolledBackMessage = "{0} {1} of {2} files were done and were put back. Nothing was changed.";
    private const string StuckMessage = "{0} {1} of {2} files were done and could not all be put back ({3}); Mods shows an unfinished apply, which the next Apply finishes.";


    // What a run changes as it goes: the record, the finished steps, the originals this run created or freed, the set-aside copies and the journal.
    private sealed class ModRunState(DeployedRecord record, ModJournal journal, IReadOnlyDictionary<string, string> preserved)
    {
        public DeployedRecord Record { get; set; } = record;
        public ModJournal Journal { get; } = journal;
        public List<ModPlanStep> Finished { get; } = [];
        public HashSet<string> Freed { get; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> Created { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> Preserved { get; } = new(preserved, ModRules.PathComparer);
        public string? DisplacedStamp { get; set; }
        public string? RollbackStamp { get; set; }
    }

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // Runs the plan's runnable steps (damaged and blocked rows are skipped). preserved names set-aside files a step may write back (displaced restore).
    // The record afterwards, the counts, or the MOD_APPLY_FAILED failure after the rollback.
    internal static (DeployedRecord Record, ModOperationResult? Result, ActionResult? Failure) Execute(ModRun run, DeployedRecord? record, ModPlan plan, string? profileId,
        IReadOnlyDictionary<string, string>? preserved = null)
    {
        var journal = new ModJournal(run.Kind, run.Install, DateTimeOffset.UtcNow, ProcessJobConnection.CurrentProcessId);
        var state = new ModRunState(record ?? new DeployedRecord(ModRecordRules.Schema, run.Install, null, null, []), journal, preserved ?? new Dictionary<string, string>());
        List<ModPlanStep> steps = plan.Steps.Where(step => step.Action is not (ModPlanAction.Damaged or ModPlanAction.Blocked)).ToList();
        if (steps.Count > 0 && !ModRecordConnection.WriteJournal(journal))
        {
            return (state.Record, null, ActionResult.Failure(ErrorCode.ModApplyFailed, JournalMessage + " Nothing was changed."));
        }
        for (int index = 0; index < steps.Count; index++)
        {
            run.Progress?.Report(new ProgressLine(ApplyingStep, index, steps.Count));
            if (RunStep(run, state, steps[index]) is { } problem)
            {
                return (state.Record, null, Failed(run, state, steps[index], problem, steps.Count));
            }
            state.Finished.Add(steps[index]);
        }
        run.Progress?.Report(new ProgressLine(ApplyingStep, steps.Count, steps.Count));
        if (steps.Count > 0)
        {
            Stamped(run, state, profileId);
        }
        return (state.Record, ResultOf(plan, state.Finished), null);
    }

    // A run that wrote something: when and for which profile it applied, then the run's end (originals no entry needs, the journal).
    private static void Stamped(ModRun run, ModRunState state, string? profileId)
    {
        state.Record = state.Record with { AppliedUtc = DateTimeOffset.UtcNow, ProfileId = profileId, InstallFolder = run.Install };
        if (!ModRecordConnection.WriteRecord(state.Record))
        {
            // Every entry was written durably at its own step; only when and for which profile the record was applied is lost.
            DataFolderConnection.AppendLogLine($"ModReconcileActions.Execute: {run.Install}: the applied time and profile could not be recorded");
        }
        Kill(run, "finished");
        FinishRun(state);
    }

    // One forward step: the game-running test, the live file against the bytes the plan saw, then (metadata-only steps) the entry, or the journal's
    // pending write, the original kept and indexed, the live bytes set aside when no store holds them, and WriteOne.
    private static string? RunStep(ModRun run, ModRunState state, ModPlanStep step)
    {
        if (run.GameRunning())
        {
            return GameStartedMessage;
        }
        ModLiveFile live = ModPlanActions.LiveOf(run.Install, step.Path);
        if (!live.Readable || !HashRules.SameOrBothAbsent(live.Present ? live.Sha256 : null, step.PreviousSha256))
        {
            return Format(ChangedMessage, step.Path);
        }
        if (step.Action is ModPlanAction.Update or ModPlanAction.Drop)
        {
            return EntryOnly(run, state, step, live);
        }
        // The source is named before the live bytes are set aside: a set-aside copy written back (displaced restore) is not the copy made now.
        (string? source, string? sourceProblem) = SourceOf(state, step.Path, step.Source, step.Owner, step.Sha256);
        if ((sourceProblem ?? Pending(run, state, step.Path, step.CaptureOriginal ? step.PreviousSha256 : null, step.Action == ModPlanAction.Restore ? step.Sha256 : null)) is { } early)
        {
            return early;
        }
        (DeployedOriginal? captured, string? problem) = step.CaptureOriginal ? Capture(run, state, step) : (null, null);
        problem ??= step.Displace is null ? null : Displace(run, state, step.Path, step.PreviousSha256!, step.PreviousSize ?? 0, step.Displace, step.Entry?.Owner);
        problem ??= WriteOne(run, state, step.Path, ModRecordRules.WritingEntryOf(step, captured), ModRecordRules.EntryAfter(step, captured), source, (step.PreviousSha256, step.Sha256), "");
        if (problem is null && step.Action == ModPlanAction.Restore)
        {
            state.Freed.Add(step.Sha256!);
        }
        return problem;
    }

    // A step that changes only the record. A dropped entry's path was just read again holding its original (put back outside the launcher), so that
    // original is freed like the one of a checked restore (review findings 33 and 34); FinishRun deletes it only when no entry references it.
    private static string? EntryOnly(ModRun run, ModRunState state, ModPlanStep step, ModLiveFile live)
    {
        if (step.Action == ModPlanAction.Drop && step.Entry?.Original is { Present: true, Sha256: { } original } && HashRules.Same(live.Sha256, original))
        {
            state.Freed.Add(original);
        }
        return Record(run, state, step.Path, ModRecordRules.EntryAfter(step, null), "recorded");
    }

    // The journal names the write under way (the original this step captures, the original it writes back) and the originals the run freed so far,
    // before anything of the step happens.
    private static string? Pending(ModRun run, ModRunState state, string path, string? captured, string? restores)
    {
        var pending = new ModPendingWrite(path, ModGameFileConnection.TemporaryPathOf(path), captured, restores);
        if (!ModRecordConnection.WriteJournal(state.Journal with { Pending = pending, Freed = state.Freed.Count == 0 ? null : state.Freed.ToList() }))
        {
            return JournalMessage;
        }
        Kill(run, "pending-written");
        return null;
    }

    // C1's order for one game write: the path checked again against the mod path rules (syntax and deny list, review finding 29: a record or plan is
    // never trusted to name a writable path), the "writing" entry flushed (when the path has one), the file written from source through the gate
    // (deleted when source is null), the live file re-hashed against hashes.Expected, then the final entry (null: the path leaves the record).
    // hashes.Previous is what the path held when the step was checked; the gate reads it again just before the move or delete.
    private static string? WriteOne(ModRun run, ModRunState state, string path, DeployedFile? writing, DeployedFile? final, string? source,
        (string? Previous, string? Expected) hashes, string stage)
    {
        if ((ModPathRules.SyntaxProblem(path) ?? ModPathRules.DeniedProblem(path)) is { } refused)
        {
            return Format(WriteMessage, path, refused);
        }
        if (writing is not null && Record(run, state, path, writing, stage + "entry-written") is { } recordProblem)
        {
            return recordProblem;
        }
        string? problem = source is null ? ModGameFileConnection.Delete(run.Install, path, hashes.Previous)
            : ModGameFileConnection.Write(run.Install, path, source, hashes.Expected!, hashes.Previous, () => Kill(run, stage + "temporary-written"));
        if (problem is not null)
        {
            return Format(WriteMessage, path, problem);
        }
        Kill(run, stage + "moved");
        ModLiveFile after = ModPlanActions.LiveOf(run.Install, path);
        if (!HashRules.SameOrBothAbsent(after.Present ? after.Sha256 : null, hashes.Expected))
        {
            return Format(VerifyMessage, path);
        }
        return Record(run, state, path, final, stage + "recorded");
    }

    // The record with one entry put in or taken out, written durably (the install folder rebinds while the record owns nothing).
    private static string? Record(ModRun run, ModRunState state, string path, DeployedFile? entry, string killPoint)
    {
        DeployedRecord changed = ModRecordRules.WithEntry(state.Record, path, entry) with { InstallFolder = run.Install };
        if (!ModRecordConnection.WriteRecord(changed))
        {
            return RecordMessage;
        }
        state.Record = changed;
        Kill(run, killPoint);
        return null;
    }

    // The live file kept as the original blob and named in the index, before the path's first game write.
    private static (DeployedOriginal? Original, string? Problem) Capture(ModRun run, ModRunState state, ModPlanStep step)
    {
        run.Progress?.Report(new ProgressLine(CapturingStep, 0, 1));
        string hash = step.PreviousSha256!;
        bool existed = ModBackupConnection.BlobExists(hash);
        (long size, string? problem) = ModBackupConnection.CaptureOriginal(ModGameFileConnection.FullPathOf(run.Install, step.Path), hash);
        if (problem is not null)
        {
            return (null, Format(CaptureMessage, step.Path, problem));
        }
        if (!existed)
        {
            state.Created.Add(hash);
        }
        Kill(run, "captured");
        if (!ModBackupConnection.AppendIndex(hash, step.Path))
        {
            return (null, IndexMessage);
        }
        Kill(run, "indexed");
        run.Progress?.Report(new ProgressLine(CapturingStep, 1, 1));
        return (new DeployedOriginal(true, hash.ToUpperInvariant(), size, ModBackupConnection.BlobRelative(hash)), null);
    }

    // The live bytes set aside in this run's displaced folder (made at the first one), remembered for a rollback. Copies kept only for a rollback (old
    // mod bytes no store holds any more) go to a folder of their own, removed when the run ends (review finding 33); the others are the user's to keep.
    private static string? Displace(ModRun run, ModRunState state, string path, string hash, long size, string reason, DeployedOwner? owner)
    {
        bool rollbackOnly = reason == ModPlanRules.KeptForRollback;
        string stamp = rollbackOnly ? state.RollbackStamp ??= DataFolderConnection.UniqueStamp() : state.DisplacedStamp ??= DataFolderConnection.UniqueStamp();
        if (ModBackupConnection.BeginDisplaced(stamp) is null)
        {
            return Format(DisplaceMessage, path, "its folder could not be made");
        }
        (string? kept, string? problem) = ModBackupConnection.Displace(stamp, ModGameFileConnection.FullPathOf(run.Install, path), new DisplacedEntry(path, hash, size, reason, owner));
        if (kept is null)
        {
            return Format(DisplaceMessage, path, problem ?? "unknown");
        }
        state.Preserved[path] = ModBackupConnection.DisplacedPathOf(stamp, path);
        Kill(run, "displaced");
        return null;
    }

    // The file whose bytes a step writes: a store file of the owner, an original blob, a set-aside copy, or null (the path ends absent).
    private static (string? Source, string? Problem) SourceOf(ModRunState state, string path, ModByteSource source, DeployedOwner? owner, string? hash)
    {
        return source switch
        {
            ModByteSource.Absent => (null, null),
            ModByteSource.Store when owner is not null => (ModStoreConnection.FilePathOf(owner.Id, owner.Version, path), null),
            ModByteSource.Original when hash is not null && ModBackupConnection.BlobExists(hash) => (ModBackupConnection.BlobPath(hash), null),
            ModByteSource.Preserved when state.Preserved.TryGetValue(path, out string? kept) => (kept, null),
            _ => (null, Format(MissingSourceMessage, path, source == ModByteSource.Original ? "its original is not in backups/mods/originals" : "no store holds them")),
        };
    }

    // A failed step: its own entry settled, the finished steps rolled back, the failure sentence.
    private static ActionResult Failed(ModRun run, ModRunState state, ModPlanStep failed, string problem, int total)
    {
        int done = state.Finished.Count;
        Settle(run, state, failed);
        string? stuck = Rollback(run, state);
        if (stuck is null)
        {
            FinishRun(state);
        }
        string message = stuck is null ? Format(RolledBackMessage, problem, done, total) : Format(StuckMessage, problem, done, total, stuck);
        DataFolderConnection.AppendLogLine($"ModReconcileActions.Failed: {run.Install}: {message}");
        return ActionResult.Failure(ErrorCode.ModApplyFailed, message);
    }

    // The step that failed: written after all (it joins the finished steps), not started (its entry goes back), or neither (left as "writing").
    private static void Settle(ModRun run, ModRunState state, ModPlanStep failed)
    {
        if (failed.Action is ModPlanAction.Update or ModPlanAction.Drop)
        {
            return;
        }
        ModLiveFile live = ModPlanActions.LiveOf(run.Install, failed.Path);
        string? hash = live.Readable && live.Present ? live.Sha256 : null;
        if (live.Readable && HashRules.SameOrBothAbsent(hash, failed.Sha256) && !HashRules.SameOrBothAbsent(failed.Sha256, failed.PreviousSha256))
        {
            state.Finished.Add(failed);
        }
        else if (live.Readable && HashRules.SameOrBothAbsent(hash, failed.PreviousSha256))
        {
            Record(run, state, failed.Path, failed.Entry, RollbackPrefix + "settled");
        }
    }

    // Undoes the finished steps newest first (H4); null when every path is back, else the first problem (the rest stay for the next Apply).
    private static string? Rollback(ModRun run, ModRunState state)
    {
        foreach (ModPlanStep step in Enumerable.Reverse(state.Finished).ToList())
        {
            string? problem = step.Action is ModPlanAction.Update or ModPlanAction.Drop
                ? Record(run, state, step.Path, step.Entry, RollbackPrefix + "recorded")
                : RollbackStep(run, state, step);
            if (problem is not null)
            {
                return problem;
            }
        }
        return null;
    }

    // One finished step undone: the live file must still hold what the run wrote; the bytes from before come back from their source and the entry
    // from before is put back, under the same write order.
    private static string? RollbackStep(ModRun run, ModRunState state, ModPlanStep step)
    {
        // A plain write of set-aside bytes (displaced restore of an unowned path) is a Rollback step itself, which RollbackOf leaves out: reversed the same way.
        ModPlanStep back = ModRecordRules.RollbackOf([step]).FirstOrDefault() ?? new ModPlanStep(step.Path, ModPlanAction.Rollback, step.Entry, step.PreviousOwner,
            step.PreviousSha256, step.PreviousSize, step.PreviousSource, step.Sha256, step.Size, step.Source, step.Owner, false, null, null);
        ModLiveFile live = ModPlanActions.LiveOf(run.Install, step.Path);
        string? hash = live.Present ? live.Sha256 : null;
        if (!live.Readable || !HashRules.SameOrBothAbsent(hash, back.PreviousSha256))
        {
            return Format(ChangedMessage, step.Path);
        }
        DeployedFile? current = state.Record.Files.FirstOrDefault(file => ModRules.SameSlot(file.Path, step.Path));
        DeployedFile? writing = (step.Entry ?? current) is { } entry ? entry with { State = DeployedState.Writing, PreviousSha256 = hash } : null;
        // An original written back is named in the journal and freed like a restore's, so a crash later in the rollback leaves no stray original.
        string? restores = back.Source == ModByteSource.Original ? back.Sha256 : null;
        (string? source, string? problem) = SourceOf(state, step.Path, back.Source, back.Owner, back.Sha256);
        problem ??= Pending(run, state, step.Path, null, restores) ?? WriteOne(run, state, step.Path, writing, step.Entry, source, (hash, back.Sha256), RollbackPrefix);
        if (problem is null && restores is not null)
        {
            state.Freed.Add(restores);
        }
        return problem;
    }

    // After a run (done or fully rolled back): the originals this run created or freed that no entry references are deleted (their paths were checked
    // to hold those bytes again), the journal goes, then the copies kept only for this run's rollback.
    private static void FinishRun(ModRunState state)
    {
        ModRecoveryActions.DeleteUnreferenced(state.Freed.Concat(state.Created), state.Record);
        if (state.RollbackStamp is { } stamp)
        {
            ModBackupConnection.RemoveDisplaced(stamp);
        }
    }

    private static ModOperationResult ResultOf(ModPlan plan, IReadOnlyList<ModPlanStep> finished)
    {
        int Count(ModPlanAction action) => finished.Count(step => step.Action == action);
        List<string> damaged = plan.Steps.Where(step => step.Action == ModPlanAction.Damaged).Select(step => step.Path).ToList();
        return new ModOperationResult(Count(ModPlanAction.Deploy), Count(ModPlanAction.Redeploy), Count(ModPlanAction.Restore), Count(ModPlanAction.Delete),
            plan.Unchanged, damaged, [], damaged.Count == 0);
    }

    // A test seam only: a hook may throw at a named point to stand for a crash there (nothing catches it).
    private static void Kill(ModRun run, string point) => run.Hooks?.KillPoint?.Invoke(point);

    private static string Format(string pattern, params object[] values) => string.Format(CultureInfo.InvariantCulture, pattern, values);

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/ModApplyActions.cs and launcher/Core/Actions/ModResolveActions.cs)
}
