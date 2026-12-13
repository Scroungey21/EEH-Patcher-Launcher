// FILE: launcher/Core/Actions/ModResolveActions.cs
// WHAT: The Mods screen's answers to what an Apply cannot decide alone (Phase 6, BUILD_PROMPT 5.4; critique C2, H2, M2, H7, C1.4): mod-resolve (a damaged file: redeploy the mod's bytes or keep the changed ones; redeploy sets the changed bytes aside first), mod-displaced-restore (a set-aside group written back, the bytes there now set aside in turn) and mod-displaced-remove (it needs no install and takes only the mods lock); the other two take the install's lock and the mods lock and finish a crashed operation first (Locked, shared with launcher/Core/Actions/ModRecordActions.cs, which holds mod-record-resolve).
// ROLE: Actions
// TALKS TO: launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/DeployedFile.cs, launcher/Core/Shapes/DeployedRecord.cs, launcher/Core/Shapes/DeployedState.cs, launcher/Core/Shapes/DisplacedArguments.cs, launcher/Core/Shapes/DisplacedEntry.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/Install.cs, launcher/Core/Shapes/ModByteSource.cs, launcher/Core/Shapes/ModDesiredFile.cs, launcher/Core/Shapes/ModLiveFile.cs, launcher/Core/Shapes/ModOperationKind.cs, launcher/Core/Shapes/ModPlan.cs, launcher/Core/Shapes/ModPlanAction.cs, launcher/Core/Shapes/ModPlanStep.cs, launcher/Core/Shapes/ModResolveArguments.cs, launcher/Core/Shapes/ModResolveChoice.cs, launcher/Core/Shapes/Profile.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Rules/ModPlanRules.cs, launcher/Core/Rules/ModRecordRules.cs, launcher/Core/Rules/ModRules.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/GameProcessConnection.cs, launcher/Core/Connections/ModBackupConnection.cs, launcher/Core/Connections/ModRecordConnection.cs, launcher/Core/Connections/PatchFolderConnection.cs, launcher/Core/Actions/InstallActions.cs, launcher/Core/Actions/ModApplyActions.cs, launcher/Core/Actions/ModPlanActions.cs, launcher/Core/Actions/ModReconcileActions.cs, launcher/Core/Actions/ModStoreActions.cs, launcher/Core/Actions/PatchWriteActions.cs, launcher/Core/Actions/ModRecoveryActions.cs, launcher/Core/Rules/HashRules.cs, launcher/Core/Shapes/ModRun.cs, launcher/Core/Shapes/ModTestHooks.cs
// EDIT HERE: the sentences and keys are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

public static class ModResolveActions
{
    public const string FileKey = "file";
    public const string ChoiceKey = "choice";
    public const string StampKey = "stamp";
    public const string RestoredKey = "restored";
    // The set-aside reason of bytes that were the game's own (a restore over a path no mod owned): the Mods screen's remove sheet warns about them.
    public const string GameOwnReason = ModPlanRules.RestoreOverUnowned;
    private const string NoFileMessage = "Give the damaged file and the choice: {\"file\": \"<game path>\", \"choice\": \"redeploy\" or \"keep\"}.";
    private const string NotOwnedMessage = "{0} is not a file the mods own. Nothing was changed.";
    private const string NotDamagedMessage = "{0} is not damaged (it holds the bytes the record expects, or the next Apply handles it). Nothing was changed.";
    private const string KeepMissingMessage = "{0} is missing, so there are no changed bytes to keep; choose redeploy. Nothing was changed.";
    private const string InUseMessage = "{0} cannot be read (it may be in use). Nothing was changed.";
    private const string NoStampMessage = "Give the set-aside group: {\"stamp\": \"<stamp>\"}.";
    private const string NoGroupMessage = "There is no set-aside group {0} in backups/mods/displaced. Nothing was changed.";
    private const string RemoveMessage = "The set-aside group {0} could not be removed (a file in it may be in use). Nothing was changed.";
    private const string LostMessage = "The launcher's record of deployed mods is missing while mods or kept originals are there. Rebuild the record in Mods first. Nothing was changed.";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The shared start of every command here: the install (INSTALL_NOT_FOUND), GAME_RUNNING, the install's lock and the mods lock (OPERATION_IN_PROGRESS),
    // a crashed operation finished, then work with the run (kind) under both locks. The data gains "install".
    internal static ActionResult Locked(string? path, Func<string, bool>? gameRunning, IProgress<ProgressLine>? progress, ModTestHooks? hooks,
        ModOperationKind kind, bool recover, Func<Install, ModRun, ActionResult> work)
    {
        ActionResult detected = InstallActions.Detect(path);
        if (!detected.Ok)
        {
            return detected;
        }
        var install = (Install)detected.Data![InstallActions.InstallKey]!;
        Func<string, bool> running = gameRunning ?? (folder => GameProcessConnection.IsRunningFrom(folder));
        if (running(install.Folder))
        {
            return PatchWriteActions.GameRunningFailure(install);
        }
        using IDisposable? held = PatchFolderConnection.LockInstall(FileSystemConnection.FinalPath(install.Folder));
        using IDisposable? mods = held is null ? null : ModRecordConnection.LockOperation();
        if (held is null || mods is null)
        {
            return held is null ? ActionResult.Failure(ErrorCode.OperationInProgress, PatchWriteActions.InstallBusyMessage) : ModStoreActions.BusyFailure();
        }
        var run = new ModRun(install.Folder, () => running(install.Folder), progress, hooks, kind);
        ActionResult result = (recover ? ModRecoveryActions.Recover(run) : null) ?? work(install, run);
        return result.Ok ? ActionResult.Success(new Dictionary<string, object?>(result.Data!) { [InstallActions.InstallKey] = install }) : result;
    }

    // mod-resolve: {"install", "file", "choice", "deployed"}. Keep records the changed bytes as the mod's (kept: a later Apply sets them aside before it
    // writes); redeploy sets them aside and writes the winning mod's bytes (or the original when no enabled mod wants the path). Refusals: INVALID_ARGUMENT,
    // INSTALL_NOT_FOUND, GAME_RUNNING, OPERATION_IN_PROGRESS, MOD_RECORD_INVALID, MOD_INSTALL_MISMATCH, MOD_NOT_FOUND (not owned), MOD_APPLY_FAILED.
    public static ActionResult Resolve(ModResolveArguments arguments, IProgress<ProgressLine>? progress, Func<string, bool>? gameRunning = null, ModTestHooks? hooks = null)
    {
        string? given = arguments.File;
        if (string.IsNullOrWhiteSpace(given) || arguments.Choice is null)
        {
            return ActionResult.Failure(ErrorCode.InvalidArgument, NoFileMessage);
        }
        string file = given.Replace('\\', '/');
        return Locked(arguments.Path, gameRunning, progress, hooks, ModOperationKind.Resolve, true, (_, run) => ResolveFile(run, file, arguments.Choice.Value));
    }

    private static ActionResult ResolveFile(ModRun run, string file, ModResolveChoice choice)
    {
        (Profile? profile, _) = ModStoreActions.ProfileOf(null);
        (ModPlanActions.ModState? state, ActionResult? failure) = ModPlanActions.StateOf(run.Install, profile);
        if (state is null || state.Mismatch is not null)
        {
            return failure ?? ActionResult.Failure(state!.Mismatch!.Code, state.Mismatch.Message);
        }
        DeployedFile? entry = state.Record?.Files.FirstOrDefault(item => ModRules.SameSlot(item.Path, file));
        ModPlan plan = ModPlanActions.PlanOf(state, false, path => ModPlanActions.LiveOf(run.Install, path), run.Progress);
        ModPlanStep? step = plan.Steps.FirstOrDefault(item => ModRules.SameSlot(item.Path, file));
        ModLiveFile live = ModPlanActions.LiveOf(run.Install, file);
        string? refusal = entry is null ? string.Format(NotOwnedMessage, file) : step?.Action != ModPlanAction.Damaged ? string.Format(NotDamagedMessage, file)
            : !live.Readable ? string.Format(InUseMessage, file) : choice == ModResolveChoice.Keep && !live.Present ? string.Format(KeepMissingMessage, file) : null;
        if (refusal is not null)
        {
            ErrorCode code = entry is null ? ErrorCode.ModNotFound : !live.Readable ? ErrorCode.ModApplyFailed : ErrorCode.InvalidArgument;
            return ActionResult.Failure(code, refusal);
        }
        (DeployedRecord? record, ActionResult? failed) = choice == ModResolveChoice.Keep ? Keep(state.Record!, entry!, live) : Redeploy(run, state, entry!, live);
        if (record is null)
        {
            return failed!;
        }
        DataFolderConnection.AppendLogLine($"ModResolveActions.Resolve: {run.Install}: {file}: {choice}");
        return ActionResult.Success(new Dictionary<string, object?> { [FileKey] = entry!.Path, [ChoiceKey] = choice, [ModApplyActions.DeployedKey] = record });
    }

    // Keep: the entry takes the live bytes and is marked kept (decision H2: the mod still owns the path; the original stays).
    private static (DeployedRecord? Record, ActionResult? Failure) Keep(DeployedRecord record, DeployedFile entry, ModLiveFile live)
    {
        DeployedRecord changed = ModRecordRules.WithEntry(record, entry.Path, entry with
        {
            Sha256 = live.Sha256!.ToUpperInvariant(), Size = live.Size, Kept = true, State = DeployedState.Deployed, PreviousSha256 = null,
        });
        return ModRecordConnection.WriteRecord(changed) ? (changed, null)
            : (null, ActionResult.Failure(ErrorCode.ModApplyFailed, "The launcher's record of deployed mods could not be written. Nothing was changed."));
    }

    // Redeploy: one step through the reconcile (the changed bytes set aside first): the winning mod's bytes, or the original (or absence) when no enabled
    // mod wants the path any more.
    private static (DeployedRecord? Record, ActionResult? Failure) Redeploy(ModRun run, ModPlanActions.ModState state, DeployedFile entry, ModLiveFile live)
    {
        ModDesiredFile? want = ModPlanActions.DesiredOf(state, false).FirstOrDefault(item => ModRules.SameSlot(item.Path, entry.Path));
        string? hash = live.Present ? live.Sha256!.ToUpperInvariant() : null;
        string? displace = hash is null ? null : ModPlanRules.RedeployOverDamaged;
        ModByteSource before = hash is null ? ModByteSource.Absent : ModByteSource.Preserved;
        ModPlanStep step = want is not null
            ? new ModPlanStep(entry.Path, ModPlanAction.Redeploy, entry, want.Owner, want.Sha256, want.Size, ModByteSource.Store, hash, live.Size, before, entry.Owner, false, displace, null)
            : entry.Original.Present
                ? new ModPlanStep(entry.Path, ModPlanAction.Restore, entry, null, entry.Original.Sha256, entry.Original.Size, ModByteSource.Original, hash, live.Size, before, entry.Owner, false, displace, null)
                : new ModPlanStep(entry.Path, ModPlanAction.Delete, entry, null, null, null, ModByteSource.Absent, hash, live.Size, before, entry.Owner, false, displace, null);
        (DeployedRecord record, _, ActionResult? failed) = ModReconcileActions.Execute(run, state.Record, new ModPlan([step], 0, null), state.Record?.ProfileId);
        return failed is null ? (record, null) : (null, failed);
    }

    // mod-displaced-restore: {"install", "stamp", "restored": [paths], "deployed"}. Each file of the group is written back (a path whose live bytes
    // already match is skipped); the bytes there now are set aside first (reason "restore", or "restore-over-unowned" over a path no mod owns); an owned path's entry takes the restored bytes as kept.
    // BACKUP_NOT_FOUND for an unknown group, MOD_APPLY_FAILED (everything done so far put back) when a write fails.
    public static ActionResult RestoreDisplaced(DisplacedArguments arguments, IProgress<ProgressLine>? progress, Func<string, bool>? gameRunning = null, ModTestHooks? hooks = null)
    {
        if (string.IsNullOrWhiteSpace(arguments.Stamp))
        {
            return ActionResult.Failure(ErrorCode.InvalidArgument, NoStampMessage);
        }
        string stamp = arguments.Stamp;
        return Locked(arguments.Path, gameRunning, progress, hooks, ModOperationKind.Restore, true, (_, run) => RestoreGroup(run, stamp));
    }

    private static ActionResult RestoreGroup(ModRun run, string stamp)
    {
        IReadOnlyList<DisplacedEntry>? files = ModBackupConnection.DisplacedStamps().Contains(stamp, StringComparer.Ordinal) ? ModStoreActions.ReadDisplacedList(stamp) : null;
        if (files is null)
        {
            return ActionResult.Failure(ErrorCode.BackupNotFound, string.Format(NoGroupMessage, stamp));
        }
        // The same state an Apply starts from: an unusable record, journal or index, another install's record, or a lost record refuse (review finding 26).
        (ModPlanActions.ModState? state, ActionResult? failure) = ModPlanActions.StateOf(run.Install, null);
        if (state is null || state.Mismatch is not null || state.RecordLost)
        {
            return failure ?? ActionResult.Failure(state!.Mismatch?.Code ?? ErrorCode.ModRecordInvalid, state.Mismatch?.Message ?? LostMessage);
        }
        (DeployedRecord? record, List<ModPlanStep> steps) = (state.Record, files.Select(file => RestoreStep(run, state.Record, file)).OfType<ModPlanStep>().ToList());
        Dictionary<string, string> preserved = files.ToDictionary(file => file.Path, file => ModBackupConnection.DisplacedPathOf(stamp, file.Path), ModRules.PathComparer);
        (DeployedRecord after, _, ActionResult? failed) = ModReconcileActions.Execute(run, record, new ModPlan(steps, files.Count - steps.Count, null), record?.ProfileId, preserved);
        if (failed is not null)
        {
            return failed;
        }
        DeployedRecord kept = after with { Files = after.Files.Select(file => steps.Any(step => ModRules.SameSlot(step.Path, file.Path)) ? file with { Kept = true } : file).ToList() };
        if (steps.Count > 0 && !ModRecordConnection.WriteRecord(kept))
        {
            return ActionResult.Failure(ErrorCode.ModApplyFailed, $"The set-aside files of {stamp} were written back, but they could not be marked as kept; the group stays in backups/mods/displaced.");
        }
        DataFolderConnection.AppendLogLine($"ModResolveActions.RestoreDisplaced: {run.Install}: {stamp}: {steps.Count} written back");
        return ActionResult.Success(new Dictionary<string, object?>
        {
            [StampKey] = stamp, [RestoredKey] = steps.Select(step => step.Path).ToList(), [ModApplyActions.DeployedKey] = steps.Count > 0 ? kept : after,
        });
    }

    // One set-aside file as a step: a redeploy of an owned path (the entry keeps its owner), a deploy-less write of an unowned path (an Update of no
    // entry is impossible, so the step carries a synthetic entry that the record does not keep); null when the live bytes already match.
    private static ModPlanStep? RestoreStep(ModRun run, DeployedRecord? record, DisplacedEntry file)
    {
        ModLiveFile live = ModPlanActions.LiveOf(run.Install, file.Path);
        string? hash = live.Present ? live.Sha256?.ToUpperInvariant() : null;
        if (HashRules.SameOrBothAbsent(hash, file.Sha256))
        {
            return null;
        }
        DeployedFile? entry = record?.Files.FirstOrDefault(item => ModRules.SameSlot(item.Path, file.Path));
        // Over a path no mod owns, the bytes there are the game's own (most often its original): their set-aside group is marked so the remove sheet
        // warns that it may hold the only copy (review finding 36).
        string? displace = hash is null ? null : entry is null ? ModPlanRules.RestoreOverUnowned : ModPlanRules.RestoreOverOwned;
        ModByteSource before = hash is null ? ModByteSource.Absent : ModByteSource.Preserved;
        return entry is not null
            ? new ModPlanStep(entry.Path, ModPlanAction.Redeploy, entry, entry.Owner, file.Sha256, file.Size, ModByteSource.Preserved, hash, live.Size, before, entry.Owner, false, displace, null)
            : new ModPlanStep(file.Path, ModPlanAction.Rollback, null, null, file.Sha256, file.Size, ModByteSource.Preserved, hash, live.Size, before, null, false, displace, null);
    }

    // mod-displaced-remove: {"stamp"}. Deletes one set-aside group for good (the Mods screen asks first). INVALID_ARGUMENT, OPERATION_IN_PROGRESS,
    // BACKUP_NOT_FOUND. Never touches the game folder, so it needs no install.
    public static ActionResult RemoveDisplaced(DisplacedArguments arguments)
    {
        if (string.IsNullOrWhiteSpace(arguments.Stamp))
        {
            return ActionResult.Failure(ErrorCode.InvalidArgument, NoStampMessage);
        }
        using IDisposable? held = ModRecordConnection.LockOperation();
        if (held is null)
        {
            return ModStoreActions.BusyFailure();
        }
        if (!ModBackupConnection.DisplacedStamps().Contains(arguments.Stamp, StringComparer.Ordinal))
        {
            return ActionResult.Failure(ErrorCode.BackupNotFound, string.Format(NoGroupMessage, arguments.Stamp));
        }
        if (!ModBackupConnection.RemoveDisplaced(arguments.Stamp))
        {
            return ActionResult.Failure(ErrorCode.Internal, string.Format(RemoveMessage, arguments.Stamp));
        }
        DataFolderConnection.AppendLogLine($"ModResolveActions.RemoveDisplaced: {arguments.Stamp}");
        return ActionResult.Success(new Dictionary<string, object?> { [StampKey] = arguments.Stamp });
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Cli/Program.cs and, from the Mods screen, by the app)
}
