// FILE: launcher/Core/Rules/PatchStateRules.cs
// WHAT: Pure decisions for patch-state (BUILD_PROMPT 7.4): the newest verify run, the patch counts of a report, the Phase 1 read-only proof of the patched build (with the helper and the write times), and the state machine itself.
// ROLE: Rules
// TALKS TO: launcher/Core/Rules/StampedNameRules.cs, launcher/Core/Shapes/PatchCounts.cs, launcher/Core/Shapes/PatchEvidence.cs, launcher/Core/Shapes/PatchState.cs, launcher/Core/Shapes/PatchStatus.cs, launcher/Core/Shapes/VerifyRun.cs
// EDIT HERE: the proof checks are ProofProblem and HelperProblem, in order; the state table is Classify, one row per line in order; the sentences are the constants in SETUP (screens show them as written).

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.RegularExpressions;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class PatchStateRules
{
    public const string NoRestorationFolder = "No restoration folder next to the install, so there is no proof of the patched build (Verify arrives in Phase 2).";
    private const string NotFoundReason = "There is no Assembly-CSharp.dll in epic_Data\\Managed.";
    private const string OriginalReason = "Assembly-CSharp.dll is the original game file: the offline patch is not applied.";
    private const string UnprovenOriginalReason = "The offline patch is not applied, or the original copy needed to check it is missing: there is no Assembly-CSharp.dll.orig and no EEHOffline.dll, so Assembly-CSharp.dll is taken to be the game's own file.";
    private const string VerifiedReason = "Assembly-CSharp.dll is the build that verify run {0} made from the original, and EEHOffline.dll is the helper it built (a read-only check of the restoration's records; Phase 2 re-patches to verify).";
    private const string StagedUnprovenReason = "Assembly-CSharp.dll matches the restoration's staged build, but it is not proved:";
    private const string OutdatedReason = "Assembly-CSharp.dll is an earlier patched build, not the current patcher output.";
    private const string ModifiedReason = "Assembly-CSharp.dll matches no known build.";
    private const string NoOriginalNote = " There is no Assembly-CSharp.dll.orig to compare it with.";
    private const string PatcherRanCheck = "patcher_ran";
    private const string PatchedMatchesLiveCheck = "patched_matches_live";
    private const string AppliedStatus = "applied";
    private const string NoOpStatus = "no-op";
    private const string FailedStatus = "failed";
    private static readonly TimeSpan SameWriteAllowance = TimeSpan.FromSeconds(5);
    private static readonly Regex VerifyRunName = new(@"^(?<stamp>\d{8}_\d{6})_verify_build$");

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The newest restoration/runs/<yyyyMMdd>_<HHmmss>_verify_build folder name not dated after now (local time, passed in), or null.
    public static string? NewestVerifyRun(IEnumerable<string> folderNames, DateTime now)
    {
        return StampedNameRules.Newest(folderNames, VerifyRunName, now);
    }

    // The patches[].status values of a patch_report.json; Total counts every patch, whatever its status.
    public static PatchCounts CountPatches(IEnumerable<string> statuses)
    {
        var list = statuses.ToList();
        return new PatchCounts(
            list.Count,
            list.Count(status => status == AppliedStatus),
            list.Count(status => status == NoOpStatus),
            list.Count(status => status == FailedStatus));
    }

    // Null when the staged build is proved to be the newest verify run's fresh patch of this install's original and the live helper is the one it built;
    // otherwise the first failing check, in plain words. The proof trusts the restoration folder's records: it catches accidents and stale files, not someone who rewrites them.
    public static string? ProofProblem(PatchEvidence evidence)
    {
        VerifyRun? run = evidence.NewestRun;
        if (run is null)
        {
            return "No verify run was found in the restoration folder.";
        }
        var failed = run.Checks.Where(check => !check.Value).Select(check => check.Key).ToList();
        bool required = run.Checks.ContainsKey(PatcherRanCheck) && run.Checks.ContainsKey(PatchedMatchesLiveCheck);
        if (!required || failed.Count > 0)
        {
            return $"The newest verify run, {run.Name}, did not pass every check{(failed.Count > 0 ? $" ({string.Join(", ", failed)})" : string.Empty)}.";
        }
        if (run.Counts is null || run.Counts.Failed != 0)
        {
            return $"The newest verify run, {run.Name}, reports failed patches.";
        }
        if (!run.ReportMatchesStaging)
        {
            return $"The staged build is not the output of the newest verify run, {run.Name}.";
        }
        if (evidence.OriginalSha256 is null || !Same(run.SourceSha256, evidence.OriginalSha256))
        {
            return $"The newest verify run, {run.Name}, patched a different original.";
        }
        return evidence.StagedSha256 is null ? "The staged build is missing." : TimeProblem(evidence, run) ?? HelperProblem(evidence);
    }

    // The patcher writes the staged DLL and its report within a second, and verify_build.py writes result.json after both (copy2 keeps the times).
    private static string? TimeProblem(PatchEvidence evidence, VerifyRun run)
    {
        DateTimeOffset? dll = evidence.StagedWrittenUtc;
        DateTimeOffset? report = evidence.StagedReportWrittenUtc;
        bool together = dll is not null && report is not null && (dll.Value - report.Value).Duration() <= SameWriteAllowance;
        bool beforeResult = dll is not null && run.ResultWrittenUtc is not null && dll.Value <= run.ResultWrittenUtc.Value + SameWriteAllowance;
        return together && beforeResult ? null : $"The staged build was not written together with the report of verify run {run.Name}, so it may not be that run's output.";
    }

    private static string? HelperProblem(PatchEvidence evidence)
    {
        if (evidence.HelperSha256 is null)
        {
            return "EEHOffline.dll, the helper the patched build needs, is missing from epic_Data\\Managed.";
        }
        if (evidence.StagedHelperSha256 is null)
        {
            return "The helper the verify run built is missing from restoration\\staging\\helper-bin.";
        }
        return Same(evidence.HelperSha256, evidence.StagedHelperSha256) ? null : "EEHOffline.dll is not the helper the verify run built.";
    }

    // The state machine of BUILD_PROMPT 7.4. proofProblemOverride replaces ProofProblem's sentence when the caller knows better (no restoration folder).
    public static PatchStatus Decide(PatchEvidence evidence, string? proofProblemOverride = null)
    {
        string? problem = proofProblemOverride ?? ProofProblem(evidence);
        string? verified = problem is null ? evidence.StagedSha256 : null;
        (PatchState state, string reason) = Classify(evidence, problem);
        return new PatchStatus(
            state, reason, evidence.LiveSha256, evidence.OriginalSha256, verified, evidence.HelperSha256, evidence.NewestRun?.Counts,
            state == PatchState.PatchedVerified ? evidence.NewestRun?.Name : null);
    }

    // Rows in order: no live DLL; the original; the proved staged build; the staged build without proof; another known build; no .orig and no helper (a
    // plain install, taken to be original); anything else. A failed proof is appended to the reason of the later rows.
    private static (PatchState State, string Reason) Classify(PatchEvidence evidence, string? problem)
    {
        string? live = evidence.LiveSha256;
        string suffix = problem is null ? string.Empty : " " + problem;
        if (live is null)
        {
            return (PatchState.NotFound, NotFoundReason);
        }
        if (Same(live, evidence.OriginalSha256))
        {
            return (PatchState.Original, OriginalReason);
        }
        if (Same(live, evidence.StagedSha256))
        {
            return problem is null
                ? (PatchState.PatchedVerified, string.Format(VerifiedReason, evidence.NewestRun?.Name))
                : (PatchState.PatchedOutdated, StagedUnprovenReason + suffix);
        }
        bool known = evidence.KnownBuildSha256s.Any(hash => Same(hash, live) && !Same(hash, evidence.OriginalSha256) && !Same(hash, evidence.StagedSha256));
        if (known)
        {
            return (PatchState.PatchedOutdated, OutdatedReason + suffix);
        }
        if (evidence.OriginalSha256 is null && evidence.HelperSha256 is null)
        {
            return (PatchState.Original, UnprovenOriginalReason);
        }
        return (PatchState.Modified, ModifiedReason + (evidence.OriginalSha256 is null ? NoOriginalNote : string.Empty) + suffix);
    }

    private static bool Same(string? first, string? second)
    {
        return first is not null && second is not null && string.Equals(first, second, StringComparison.OrdinalIgnoreCase);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/PatchActions.cs)
}
