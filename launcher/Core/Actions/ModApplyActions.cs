// FILE: launcher/Core/Actions/ModApplyActions.cs
// WHAT: The reconcile of the mods into the game folder (Phase 6, BUILD_PROMPT 5.4 "Apply now", 6.5; plan C.2 and C.3): mod-apply (GAME_RUNNING for this install, the install's lock, the mods lock, recovery, the plan, its refusals, the checks, the run), the reconcile core every caller shares (it takes no lock), Play's two hooks (the check before the save backup, the apply at the seam; both only when the launcher has mod state) and remove-patch's revert of every mod first (critique H5: under the mods lock, the revert under its own install lock, then the patch removal).
// ROLE: Actions
// TALKS TO: launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/DeployedRecord.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/Install.cs, launcher/Core/Shapes/ModApplyArguments.cs, launcher/Core/Shapes/ModOperationKind.cs, launcher/Core/Shapes/ModOperationResult.cs, launcher/Core/Shapes/ModPlan.cs, launcher/Core/Shapes/ModPlanAction.cs, launcher/Core/Shapes/ModProblem.cs, launcher/Core/Shapes/ModSessionCounts.cs, launcher/Core/Shapes/Profile.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Shapes/ModRun.cs, launcher/Core/Shapes/ModTestHooks.cs, launcher/Core/Rules/HashRules.cs, launcher/Core/Rules/ModRecordRules.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/GameProcessConnection.cs, launcher/Core/Connections/ModRecordConnection.cs, launcher/Core/Connections/PatchFolderConnection.cs, launcher/Core/Actions/InstallActions.cs, launcher/Core/Actions/ModPlanActions.cs, launcher/Core/Actions/ModReconcileActions.cs, launcher/Core/Actions/ModRecoveryActions.cs, launcher/Core/Actions/ModStoreActions.cs, launcher/Core/Actions/PatchWriteActions.cs
// EDIT HERE: the order of mod-apply is Apply (refusals, locks) then Reconcile (recovery, plan, run); the result keys are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

public static class ModApplyActions
{
    public const string OperationKey = "operation";
    public const string DeployedKey = "deployed";
    public const string ModsKey = "mods";
    public const string CheckingModsStep = ModPlanActions.CheckingStep;
    public const string ApplyingModsStep = ModReconcileActions.ApplyingStep;
    public const string RevertedMessage = "The mods had been reverted first: every file they owned holds its original again.";



    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // mod-apply: {"install", "operation": ModOperationResult, "deployed": DeployedRecord}. Refusals in order: INSTALL_NOT_FOUND, GAME_RUNNING (this
    // install, critique L5), OPERATION_IN_PROGRESS (the install's lock, then the mods lock), then the reconcile's own (Reconcile).
    public static ActionResult Apply(ModApplyArguments arguments, IProgress<ProgressLine>? progress, Func<string, bool>? gameRunning = null, ModTestHooks? hooks = null)
    {
        ActionResult detected = InstallActions.Detect(arguments.Path);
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
        var run = new ModRun(install.Folder, () => running(install.Folder), progress, hooks, arguments.RevertAll ? ModOperationKind.Revert : ModOperationKind.Apply);
        ActionResult result = Reconcile(run, arguments.RevertAll);
        return result.Ok ? ActionResult.Success(new Dictionary<string, object?>(result.Data!) { [InstallActions.InstallKey] = install }) : result;
    }

    // The reconcile core (no lock taken: the callers hold the install's lock and the mods lock): recovery, the state, the plan and its refusal
    // (MOD_RECORD_INVALID, MOD_INSTALL_MISMATCH, MOD_BLOCKED, MOD_APPLY_FAILED for a file in use, MOD_DAMAGED when reverting every mod), the
    // checks (MOD_BLOCKED for a path too long, DISK_FULL), then the run. {"operation", "deployed"}.
    internal static ActionResult Reconcile(ModRun run, bool revertAll)
    {
        Profile? profile = null;
        if (!revertAll)
        {
            (profile, ActionResult? noProfile) = ModStoreActions.ProfileOf(null);
            if (profile is null)
            {
                return noProfile!;
            }
        }
        (ModPlanActions.ModState? state, ModPlan? plan, ActionResult? refused) = Prepared(run, profile, revertAll, play: false);
        if (state is null || plan is null)
        {
            return refused!;
        }
        (DeployedRecord record, ModOperationResult? result, ActionResult? failed) = ModReconcileActions.Execute(run, state.Record, plan, profile?.Id);
        if (failed is not null)
        {
            return failed;
        }
        ModPlanActions.RememberReadings(run.Install, record, plan);
        ModOperationResult operation = result! with { OriginalsDiffering = OriginalsDiffering(run.Install, plan) };
        DataFolderConnection.AppendLogLine($"ModApplyActions.Reconcile: {run.Install}: {operation.Deployed} deployed, {operation.Redeployed} redeployed, {operation.Restored} restored, {operation.Removed} removed, {operation.Damaged.Count} damaged");
        return ActionResult.Success(new Dictionary<string, object?> { [OperationKey] = operation, [DeployedKey] = record });
    }

    // Recovery, the state and the plan with every refusal before a write; Play also refuses while a file is damaged (decision H2).
    private static (ModPlanActions.ModState? State, ModPlan? Plan, ActionResult? Failure) Prepared(ModRun run, Profile? profile, bool revertAll, bool play)
    {
        if (ModRecoveryActions.Recover(run) is { } unfinished)
        {
            return (null, null, unfinished);
        }
        (ModPlanActions.ModState? state, ActionResult? failure) = ModPlanActions.StateOf(run.Install, profile);
        if (state is null || state.Mismatch is not null)
        {
            return (null, null, failure ?? Failure(state!.Mismatch!));
        }
        ModProblem? blocked = ModPlanActions.BlockedOf(state, revertAll);
        ModPlan plan = ModPlanActions.PlanOf(state, revertAll, path => ModPlanActions.LiveOf(run.Install, path), run.Progress);
        ModProblem? refusal = plan.Refusal is { Code: ErrorCode.ModRecordInvalid } ? plan.Refusal
            : blocked ?? (play ? ModRecordRules.PlayRefusal(plan) : plan.Refusal);
        if (refusal is not null)
        {
            DataFolderConnection.AppendLogLine($"ModApplyActions.Prepared: {run.Install}: refused {refusal.Code}: {refusal.Message}");
            return (null, null, Failure(refusal));
        }
        ActionResult? preflight = ModPlanActions.PreflightOf(state, plan);
        return preflight is null ? (state, plan, null) : (null, null, preflight);
    }

    // The restored paths whose original is not the baseline's bytes (information only); empty without a baseline.
    private static IReadOnlyList<string> OriginalsDiffering(string install, ModPlan plan)
    {
        IReadOnlyDictionary<string, string> baseline = InstallActions.BaselineHashes(install);
        return plan.Steps.Where(step => step.Action == ModPlanAction.Restore && baseline.TryGetValue(step.Path, out string? expected) && !HashRules.SameOrBothAbsent(expected, step.Sha256))
            .Select(step => step.Path).ToList();
    }

    // What Play's check hands to its apply: the mods lock (held until disposed, before the game starts), the run, the state and the plan.
    internal sealed class ModPlayGate(IDisposable held, ModRun run, ModPlanActions.ModState state, ModPlan plan) : IDisposable
    {
        public ModRun Run { get; } = run;
        public ModPlanActions.ModState State { get; } = state;
        public ModPlan Plan { get; } = plan;

        public void Dispose() => held.Dispose();
    }
    // Play's check, before the save backup (plan C.3): nothing at all without mod state (a Phase 4 Play keeps its exact steps); otherwise the mods lock
    // (OPERATION_IN_PROGRESS), recovery, the plan (checking-mods) and every refusal, MOD_DAMAGED included. The gate holds the mods lock.
    internal static (ModPlayGate? Gate, ActionResult? Refusal) PlayCheck(string install, Profile profile, IProgress<ProgressLine>? progress, Func<bool> gameRunning)
    {
        if (!ModStoreActions.HasModState())
        {
            return (null, null);
        }
        IDisposable? held = ModRecordConnection.LockOperation();
        if (held is null)
        {
            return (null, ModStoreActions.BusyFailure());
        }
        var run = new ModRun(install, gameRunning, progress, null, ModOperationKind.Apply);
        (ModPlanActions.ModState? state, ModPlan? plan, ActionResult? refused) = Prepared(run, profile, revertAll: false, play: true);
        if (state is null || plan is null)
        {
            held.Dispose();
            return (null, refused);
        }
        return (new ModPlayGate(held, run, state, plan), null);
    }

    // Play's apply at the seam (applying-mods): the counts, or MOD_APPLY_FAILED after the rollback.
    internal static (ModSessionCounts? Counts, ActionResult? Failure) PlayApply(ModPlayGate gate, string profileId)
    {
        (DeployedRecord record, ModOperationResult? result, ActionResult? failed) = ModReconcileActions.Execute(gate.Run, gate.State.Record, gate.Plan, profileId);
        if (failed is not null)
        {
            return (null, failed);
        }
        ModPlanActions.RememberReadings(gate.Run.Install, record, gate.Plan);
        return (new ModSessionCounts(result!.Deployed + result.Redeployed, result.Restored + result.Removed), null);
    }

    // remove-patch with revertMods (critique H5): GAME_RUNNING, the mods lock held throughout; with mod state every mod is reverted under the install's
    // own lock (released before the patch removal takes it again); a failed revert returns with the patch untouched. The removal's data gains "mods".
    public static ActionResult WithModsReverted(string? path, IProgress<ProgressLine>? progress, Func<string, bool>? gameRunning, Func<ActionResult> removePatch)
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
        using IDisposable? mods = ModRecordConnection.LockOperation();
        if (mods is null)
        {
            return ModStoreActions.BusyFailure();
        }
        ActionResult? reverted = ModStoreActions.HasModState() ? RevertAll(install, progress, running) : null;
        if (reverted is { Ok: false })
        {
            return reverted;
        }
        return Combined(removePatch(), reverted);
    }

    // The removal's result with the revert's counts; the mods were reverted even when the patch removal then refused, so its failure says so (its own
    // "Nothing was changed" is about the patch).
    private static ActionResult Combined(ActionResult removed, ActionResult? reverted)
    {
        if (reverted is null)
        {
            return removed;
        }
        return removed.Ok ? ActionResult.Success(new Dictionary<string, object?>(removed.Data!) { [ModsKey] = reverted.Data![OperationKey] })
            : ActionResult.Failure(removed.Error!.Code, removed.Error.Message + " " + RevertedMessage);
    }

    private static ActionResult RevertAll(Install install, IProgress<ProgressLine>? progress, Func<string, bool> running)
    {
        using IDisposable? held = PatchFolderConnection.LockInstall(FileSystemConnection.FinalPath(install.Folder));
        if (held is null)
        {
            return ActionResult.Failure(ErrorCode.OperationInProgress, PatchWriteActions.InstallBusyMessage);
        }
        return Reconcile(new ModRun(install.Folder, () => running(install.Folder), progress, null, ModOperationKind.Revert), revertAll: true);
    }

    private static ActionResult Failure(ModProblem problem) => ActionResult.Failure(problem.Code, problem.Message);

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Cli/Program.cs, launcher/Core/Actions/PlayActions.cs and launcher/Core/Actions/PatchActions.cs)
}
