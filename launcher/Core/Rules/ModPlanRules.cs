// FILE: launcher/Core/Rules/ModPlanRules.cs
// WHAT: The pure reconcile plan (BUILD_PROMPT 5.4 "reconcile, never patch over"): the desired files after "later wins", then one step per game path from mods/deployed.json, the desired files and the live hashes: deploy, redeploy, restore, delete, update the owner, drop, damaged or blocked, in execution order, with the refusal that stops a whole apply (a lost record while mod bytes are live, a file in use, a blocked path, reverting every mod over a damaged file).
// ROLE: Rules
// TALKS TO: launcher/Core/Rules/AndroidModRules.cs, launcher/Core/Rules/HashRules.cs, launcher/Core/Rules/ModPathRules.cs, launcher/Core/Rules/ModRules.cs, launcher/Core/Shapes/DeployedFile.cs, launcher/Core/Shapes/DeployedOwner.cs, launcher/Core/Shapes/DeployedState.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/InstalledMod.cs, launcher/Core/Shapes/ModByteSource.cs, launcher/Core/Shapes/ModDesiredFile.cs, launcher/Core/Shapes/ModFile.cs, launcher/Core/Shapes/ModLiveFile.cs, launcher/Core/Shapes/ModPlan.cs, launcher/Core/Shapes/ModPlanAction.cs, launcher/Core/Shapes/ModPlanInput.cs, launcher/Core/Shapes/ModPlanStep.cs, launcher/Core/Shapes/ModProblem.cs, launcher/Core/Shapes/ModStoreFile.cs
// EDIT HERE: the per-path decision is StepOf (first matching case wins); the sentences are in SETUP. The record after each step, recovery and rollback are in launcher/Core/Rules/ModRecordRules.cs.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class ModPlanRules
{
    public const string RedeployOverKept = "redeploy-over-kept";
    public const string RestoreOverKept = "restore-over-kept";
    public const string RedeployOverDamaged = "redeploy-over-damaged";
    // Live bytes no store holds, set aside so a failed run can put them back.
    public const string KeptForRollback = "rollback";
    // A displaced restore (mod-displaced-restore): the bytes it writes over, on a path a mod owns or on one no mod owns (then often the game's original).
    public const string RestoreOverOwned = "restore";
    public const string RestoreOverUnowned = "restore-over-unowned";
    private const string LostMessage = "The launcher's record of deployed mods (mods/deployed.json) is missing, but {0} still holds a mod's bytes or was changed by a mod. Nothing was changed. Rebuild the record in Mods, or put the original files back (Steam: Verify integrity) and apply again.";
    private const string InUseMessage = "{0} is in use by another program and could not be read. Close that program and try again. Nothing was changed.";
    private const string LinkMessage = "{0} is a link (a reparse point); the launcher never writes through links.";
    private const string BlockedMessage = "The mods cannot be applied: {0} Nothing was changed.";
    private const string DamagedMessage = "{0} was changed outside the launcher. Open Mods to redeploy it or keep it.";
    private const string SeveralDamagedMessage = "{0} were changed outside the launcher. Open Mods to redeploy them or keep them.";
    private const string UnfinishedMessage = "A mod apply did not finish writing this file.";
    private const string ChangedMessage = "Changed outside the launcher.";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The desired files of the enabled mods in load order: per path (case ignored) the last mod that lists it wins, with the bytes its store holds;
    // the slot's spelling is a known one (deployed entries, then the baseline) or the first enabling mod's. Sorted by path.
    public static IReadOnlyList<ModDesiredFile> DesiredOf(IReadOnlyList<InstalledMod> enabledInOrder, IEnumerable<string> knownSpellings)
    {
        var winners = new Dictionary<string, ModDesiredFile>(ModRules.PathComparer);
        var spellings = new Dictionary<string, string>(ModRules.PathComparer);
        foreach (InstalledMod mod in enabledInOrder)
        {
            foreach (ModFile file in mod.Manifest.Files.Where(file => !AndroidModRules.IsPayload(file.Path)))
            {
                ModStoreFile? stored = mod.Store.Files.FirstOrDefault(candidate => ModRules.SameSlot(candidate.Path, file.Path));
                spellings.TryAdd(file.Path, file.Path);
                if (stored is not null)
                {
                    winners[file.Path] = new ModDesiredFile(file.Path, new DeployedOwner(mod.Manifest.Id, mod.Manifest.Version), file.Operation, stored.Sha256, stored.Size);
                }
            }
        }
        List<string> known = knownSpellings.ToList();
        return winners.Values.Select(want => want with { Path = ModPathRules.SpellingOf(spellings[want.Path], known) })
            .OrderBy(want => want.Path, ModRules.PathComparer).ToList();
    }

    // The plan: one step per path of deployed and desired (with a lost record also every path the store and the originals index name), in execution
    // order, and the refusal that stops everything before a write.
    public static ModPlan Plan(ModPlanInput input)
    {
        IReadOnlyList<ModDesiredFile> desired = input.RevertAll ? [] : input.Desired;
        var steps = new List<ModPlanStep>();
        var refusals = new List<ModProblem>();
        int unchanged = 0;
        foreach (string path in PathsOf(input, desired))
        {
            DeployedFile? entry = input.Deployed?.Files.FirstOrDefault(file => ModRules.SameSlot(file.Path, path));
            ModDesiredFile? want = desired.FirstOrDefault(file => ModRules.SameSlot(file.Path, path));
            (ModPlanStep? step, ModProblem? refusal) = StepOf(path, entry, want, LiveOf(input.Live, path), input);
            unchanged += step is null && refusal is null && entry is not null ? 1 : 0;
            steps.AddRange(step is null ? [] : [step]);
            refusals.AddRange(refusal is null ? [] : [refusal]);
        }
        List<ModPlanStep> ordered = steps.OrderBy(step => RankOf(step.Action)).ThenBy(step => step.Path, ModRules.PathComparer).ToList();
        return new ModPlan(ordered, unchanged, RefusalOf(refusals, ordered, input.RevertAll));
    }

    // The reading of a path whatever the comparer of the reading's dictionary (a slot ignores case).
    private static ModLiveFile? LiveOf(IReadOnlyDictionary<string, ModLiveFile> live, string path)
    {
        return live.TryGetValue(path, out ModLiveFile? found) ? found : live.FirstOrDefault(pair => ModRules.SameSlot(pair.Key, path)).Value;
    }

    // Deployed spellings first, then desired, then (lost record) the store's and the originals index's paths; each slot once.
    private static IEnumerable<string> PathsOf(ModPlanInput input, IReadOnlyList<ModDesiredFile> desired)
    {
        IEnumerable<string> lost = input.RecordLost
            ? input.Installed.SelectMany(mod => mod.Manifest.Files.Select(file => file.Path)).Where(path => !AndroidModRules.IsPayload(path))
                .Concat(input.OriginalIndex.Values.SelectMany(paths => paths))
            : [];
        IEnumerable<string> all = (input.Deployed?.Files.Select(file => file.Path) ?? []).Concat(desired.Select(file => file.Path)).Concat(lost);
        return all.Distinct(ModRules.PathComparer).ToList();
    }

    // One path, first matching case wins: unreadable; not owned (lost record, deploy, nothing); unfinished; changed (put back outside, or damaged);
    // not wanted (restore or delete); blocked by its op; unchanged or owner only; redeploy.
    private static (ModPlanStep? Step, ModProblem? Refusal) StepOf(string path, DeployedFile? entry, ModDesiredFile? want, ModLiveFile? live, ModPlanInput input)
    {
        if (live is null || !live.Readable)
        {
            return (null, new ModProblem(ErrorCode.ModApplyFailed, Format(InUseMessage, path)));
        }
        if (entry is null)
        {
            return input.RecordLost && LostBytes(path, live, input) ? (null, new ModProblem(ErrorCode.ModRecordInvalid, Format(LostMessage, path)))
                : want is null ? (null, null)
                : (DeployOf(path, want, live), null);
        }
        if (live.Link)
        {
            return (Marked(path, ModPlanAction.Blocked, entry, live, Format(LinkMessage, path)), null);
        }
        string? liveHash = live.Present ? live.Sha256 : null;
        if (entry.State == DeployedState.Writing || !HashRules.SameOrBothAbsent(liveHash, entry.Sha256))
        {
            return (ChangedOf(path, entry, want, live), null);
        }
        if (want is null)
        {
            return (RestoreOf(path, entry, live, input), null);
        }
        return (KeptOrRedeployOf(path, entry, want, live, input), null);
    }

    // Not owned and wanted: the op against the live file, then a deploy that captures the live file as the original first.
    private static ModPlanStep DeployOf(string path, ModDesiredFile want, ModLiveFile live)
    {
        string? problem = live.Link ? Format(LinkMessage, path) : ModPathRules.OperationProblem(want.Owner.Id, want.Operation, path, live.Present);
        if (problem is not null)
        {
            return Marked(path, ModPlanAction.Blocked, null, live, problem);
        }
        return new ModPlanStep(path, ModPlanAction.Deploy, null, want.Owner, want.Sha256, want.Size, ModByteSource.Store,
            HashOf(live), live.Size, live.Present ? ModByteSource.Original : ModByteSource.Absent, null, live.Present, null, null);
    }

    // Owned, and the live bytes are not the expected ones: back to the original means put back outside (redeploy when wanted, else drop the entry);
    // anything else (or an unfinished write) is damaged until the user chooses.
    private static ModPlanStep ChangedOf(string path, DeployedFile entry, ModDesiredFile? want, ModLiveFile live)
    {
        bool original = entry.State == DeployedState.Deployed && HashRules.SameOrBothAbsent(HashOf(live), entry.Original.Present ? entry.Original.Sha256 : null);
        if (!original)
        {
            return Marked(path, ModPlanAction.Damaged, entry, live, entry.State == DeployedState.Writing ? UnfinishedMessage : ChangedMessage);
        }
        if (want is null)
        {
            return Marked(path, ModPlanAction.Drop, entry, live, null) with { PreviousSource = live.Present ? ModByteSource.Original : ModByteSource.Absent };
        }
        ModByteSource previous = live.Present ? ModByteSource.Original : ModByteSource.Absent;
        return OperationBlock(path, entry, want, live)
            ?? new ModPlanStep(path, ModPlanAction.Redeploy, entry, want.Owner, want.Sha256, want.Size, ModByteSource.Store, HashOf(live), live.Size, previous, null, false, null, null);
    }

    // Owned, unchanged, no longer wanted: the original comes back (or the added file goes); kept bytes are set aside first.
    private static ModPlanStep RestoreOf(string path, DeployedFile entry, ModLiveFile live, ModPlanInput input)
    {
        (ModByteSource source, DeployedOwner? holder, string? displace) = PreviousOf(path, entry, live, input, RestoreOverKept);
        ModPlanAction action = entry.Original.Present ? ModPlanAction.Restore : ModPlanAction.Delete;
        return new ModPlanStep(path, action, entry, null, entry.Original.Present ? entry.Original.Sha256 : null, entry.Original.Size,
            entry.Original.Present ? ModByteSource.Original : ModByteSource.Absent, HashOf(live), live.Size, source, holder, false, displace, null);
    }

    // Owned, unchanged, wanted: nothing (same bytes, or kept with the same owner version), the owner only, or a redeploy (kept bytes set aside first).
    private static ModPlanStep? KeptOrRedeployOf(string path, DeployedFile entry, ModDesiredFile want, ModLiveFile live, ModPlanInput input)
    {
        if (OperationBlock(path, entry, want, live) is { } blocked)
        {
            return blocked;
        }
        bool sameOwner = entry.Owner == want.Owner;
        bool stays = entry.Kept ? sameOwner : HashRules.SameOrBothAbsent(entry.Sha256, want.Sha256);
        if (stays)
        {
            return sameOwner ? null : new ModPlanStep(path, ModPlanAction.Update, entry, want.Owner, entry.Sha256, entry.Size, ModByteSource.Store,
                entry.Sha256, entry.Size, ModByteSource.Store, entry.Owner, false, null, null);
        }
        (ModByteSource source, DeployedOwner? holder, string? displace) = PreviousOf(path, entry, live, input, RedeployOverKept);
        return new ModPlanStep(path, ModPlanAction.Redeploy, entry, want.Owner, want.Sha256, want.Size, ModByteSource.Store, HashOf(live), live.Size,
            source, holder, false, displace, null);
    }

    // The op checked against the recorded original (the state before mods) for an owned path.
    private static ModPlanStep? OperationBlock(string path, DeployedFile entry, ModDesiredFile want, ModLiveFile live)
    {
        string? problem = ModPathRules.OperationProblem(want.Owner.Id, want.Operation, path, entry.Original.Present);
        return problem is null ? null : Marked(path, ModPlanAction.Blocked, entry, live, problem);
    }

    // Where the live bytes of an owned path can be found again: absent; kept (set aside, keptReason); the original; a store version holding them;
    // otherwise set aside for a rollback.
    private static (ModByteSource Source, DeployedOwner? Holder, string? Displace) PreviousOf(string path, DeployedFile entry, ModLiveFile live, ModPlanInput input, string keptReason)
    {
        string? hash = HashOf(live);
        if (hash is null)
        {
            return (ModByteSource.Absent, null, null);
        }
        if (entry.Kept)
        {
            return (ModByteSource.Preserved, null, keptReason);
        }
        if (entry.Original.Present && HashRules.SameOrBothAbsent(hash, entry.Original.Sha256))
        {
            return (ModByteSource.Original, null, null);
        }
        InstalledMod? holder = input.Installed.FirstOrDefault(mod => mod.Store.Files.Any(file => ModRules.SameSlot(file.Path, path) && HashRules.SameOrBothAbsent(file.Sha256, hash)));
        return holder is null ? (ModByteSource.Preserved, null, KeptForRollback) : (ModByteSource.Store, new DeployedOwner(holder.Manifest.Id, holder.Manifest.Version), null);
    }

    // With a lost record: the live bytes are some installed mod's bytes for this path, or the originals index names the path and the live file is
    // none of the originals captured from it.
    private static bool LostBytes(string path, ModLiveFile live, ModPlanInput input)
    {
        string? hash = HashOf(live);
        bool storeBytes = hash is not null && input.Installed.Any(mod => mod.Store.Files.Any(file => ModRules.SameSlot(file.Path, path) && HashRules.SameOrBothAbsent(file.Sha256, hash)));
        List<string> originals = input.OriginalIndex.Where(pair => pair.Value.Any(indexed => ModRules.SameSlot(indexed, path))).Select(pair => pair.Key).ToList();
        return storeBytes || (originals.Count > 0 && !originals.Any(original => HashRules.SameOrBothAbsent(original, hash)));
    }

    private static ModPlanStep Marked(string path, ModPlanAction action, DeployedFile? entry, ModLiveFile live, string? reason)
    {
        return new ModPlanStep(path, action, entry, entry?.Owner, entry?.Sha256, entry?.Size, ModByteSource.Store, HashOf(live), live.Size,
            live.Present ? ModByteSource.Preserved : ModByteSource.Absent, null, false, null, reason);
    }

    // The first refusal kind found: a lost record, a file in use, every blocked path, then (reverting every mod) the damaged paths.
    private static ModProblem? RefusalOf(List<ModProblem> refusals, List<ModPlanStep> steps, bool revertAll)
    {
        ModProblem? first = refusals.FirstOrDefault(problem => problem.Code == ErrorCode.ModRecordInvalid) ?? refusals.FirstOrDefault();
        List<string> blocked = steps.Where(step => step.Action == ModPlanAction.Blocked).Select(step => step.Reason!).ToList();
        if (first is not null || blocked.Count > 0)
        {
            return first ?? new ModProblem(ErrorCode.ModBlocked, Format(BlockedMessage, string.Join(" ", blocked)));
        }
        return revertAll ? DamagedProblem(steps) : null;
    }

    // MOD_DAMAGED naming the damaged paths (Play's refusal, and reverting every mod), or null when none is damaged.
    public static ModProblem? DamagedProblem(IReadOnlyList<ModPlanStep> steps)
    {
        List<string> damaged = steps.Where(step => step.Action == ModPlanAction.Damaged).Select(step => step.Path).ToList();
        return damaged.Count == 0 ? null
            : new ModProblem(ErrorCode.ModDamaged, damaged.Count == 1 ? Format(DamagedMessage, damaged[0]) : Format(SeveralDamagedMessage, string.Join(", ", damaged)));
    }

    // Metadata first (no game write), then restores and deletes (they free space), redeploys, deploys; damaged and blocked rows last (never run).
    private static int RankOf(ModPlanAction action) => action switch
    {
        ModPlanAction.Update or ModPlanAction.Drop => 0,
        ModPlanAction.Restore or ModPlanAction.Delete => 1,
        ModPlanAction.Redeploy => 2,
        ModPlanAction.Deploy => 3,
        ModPlanAction.Damaged => 4,
        _ => 5,
    };

    private static string? HashOf(ModLiveFile live) => live.Present ? live.Sha256 : null;

    private static string Format(string pattern, params object[] values) => string.Format(CultureInfo.InvariantCulture, pattern, values);

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by the mod actions and launcher/Tests/Rules/ModPlanRulesTests.cs)
}
