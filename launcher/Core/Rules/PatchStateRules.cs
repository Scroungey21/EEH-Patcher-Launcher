// FILE: launcher/Core/Rules/PatchStateRules.cs
// WHAT: Pure decisions for patch-state (BUILD_PROMPT 7.4): the newest verify run, the patch counts of a report, the Phase 1 read-only proof of the patched build (with the helper and the write times), the Phase 2 verify records of the launcher's own re-patch, the left-over operation journal, and the state machine itself (also for a backup's two files, StateOf).
// ROLE: Rules
// TALKS TO: launcher/Core/Rules/HashRules.cs, launcher/Core/Rules/StampedNameRules.cs, launcher/Core/Shapes/PatchCounts.cs, launcher/Core/Shapes/PatchEvidence.cs, launcher/Core/Shapes/PatchJournal.cs, launcher/Core/Shapes/PatchOperation.cs, launcher/Core/Shapes/PatchState.cs, launcher/Core/Shapes/PatchStatus.cs, launcher/Core/Shapes/PatchVerifyRecord.cs, launcher/Core/Shapes/VerifyRun.cs
// EDIT HERE: the row order is Decide (record proof, then the Phase 1 table Classify, then Sharpen or Superseded, then the journal); the proof checks are ProofProblem and HelperProblem, in order;
//            the sentences are the constants in SETUP (screens show them as written). Times in sentences are shown in the zone the caller passes (UTC when none).

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using System.Text.RegularExpressions;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class PatchStateRules
{
    public const string NoRestorationFolder = "No verify record and no restoration folder, so there is no proof of the patched build: run Verify.";
    private const string NotFoundReason = "There is no Assembly-CSharp.dll in epic_Data\\Managed.";
    private const string OriginalReason = "Assembly-CSharp.dll is the original game file: the offline patch is not applied.";
    private const string HelperLeftNote = " EEHOffline.dll is still in the folder.";
    private const string UnprovenOriginalReason = "The offline patch is not applied, or the original copy needed to check it is missing: there is no Assembly-CSharp.dll.orig and no EEHOffline.dll, so Assembly-CSharp.dll is taken to be the game's own file.";
    private const string VerifiedReason = "Assembly-CSharp.dll is the build that verify run {0} made from the original, and EEHOffline.dll is the helper it built (a read-only check of the restoration's records).";
    private const string RecordVerifiedReason = "Assembly-CSharp.dll is the fresh patch of the original that this launcher made on {0}, and EEHOffline.dll is the helper it ships.";
    private const string RecordHelperMissingReason = "Assembly-CSharp.dll is the fresh patch, but EEHOffline.dll is missing.";
    private const string RecordHelperOtherReason = "Assembly-CSharp.dll is the fresh patch, but EEHOffline.dll is not the helper this launcher ships.";
    private const string OtherPatcherReason = "Assembly-CSharp.dll is a fresh patch of the original verified with another patcher build; run Verify again.";
    private const string StagedUnprovenReason = "Assembly-CSharp.dll matches the restoration's staged build, but it is not proved:";
    private const string OutdatedReason = "Assembly-CSharp.dll is an earlier patched build, not the current patcher output.";
    private const string SupersededReason = "Assembly-CSharp.dll and EEHOffline.dll are the restoration's verified build, but an earlier one: this launcher ships a newer helper. Repair puts the current patch in place.";
    private const string ModifiedReason = "Assembly-CSharp.dll matches no known build.";
    private const string NoOriginalNote = " There is no Assembly-CSharp.dll.orig to compare it with.";
    private const string InterruptedWithBackup = " An earlier {0} did not finish (started {1}). Its backup is {2}: roll back to it, or Repair.";
    private const string InterruptedWithoutBackup = " An earlier {0} did not finish (started {1}) before its backup was written, so it changed no game file.";
    private const string TimeFormat = "yyyy-MM-dd HH:mm";
    private const string PatcherRanCheck = "patcher_ran";
    private const string PatchedMatchesLiveCheck = "patched_matches_live";
    private const string AppliedStatus = "applied";
    private const string NoOpStatus = "no-op";
    public const string FailedStatus = "failed";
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
        if (evidence.OriginalSha256 is null || !HashRules.Same(run.SourceSha256, evidence.OriginalSha256))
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
        return HashRules.Same(evidence.HelperSha256, evidence.StagedHelperSha256) ? null : "EEHOffline.dll is not the helper the verify run built.";
    }

    // The state machine of BUILD_PROMPT 7.4 with the Phase 2 rows (launcher/DECISIONS.md): (1) no live DLL, (2) the original, (3) a verify record of the
    // shipped patcher with the shipped helper, (4) the Phase 1 table as it was, (4b, Phase 5) a Phase 1 verified build whose helper is not the shipped
    // helper is outdated, (5) records that sharpen a Phase 1 modified or outdated answer, never a verified one, (6) a left-over journal adds Interrupted
    // and a sentence. proofProblemOverride replaces ProofProblem's sentence (no restoration folder);
    // zone is where the sentences' times are shown (UTC when null).
    public static PatchStatus Decide(PatchEvidence evidence, string? proofProblemOverride = null, TimeZoneInfo? zone = null)
    {
        TimeZoneInfo shownZone = zone ?? TimeZoneInfo.Utc;
        PatchStatus status = RecordProof(evidence, shownZone) ?? PhaseOneDecide(evidence, proofProblemOverride);
        status = status.State is PatchState.Modified or PatchState.PatchedOutdated ? Sharpen(evidence, status) : Superseded(evidence, status);
        return evidence.Journal is null ? status : status with
        {
            Interrupted = evidence.Journal,
            Reason = status.Reason + InterruptedSentence(evidence.Journal, Shown(evidence.Journal.StartedUtc, shownZone)),
        };
    }

    // What the state would be with these two files in place of the live ones (a backup's files, for the Roll back list); the journal is left out.
    public static PatchState StateOf(string? assemblySha256, string? helperSha256, PatchEvidence evidence, string? proofProblemOverride = null)
    {
        PatchEvidence replaced = evidence with { LiveSha256 = assemblySha256, HelperSha256 = helperSha256, Journal = null };
        return Decide(replaced, proofProblemOverride).State;
    }

    // " An earlier repair did not finish (started 2026-12-06 14:03). Its backup is 20261206_140301: roll back to it, or Repair." localTime is already formatted.
    public static string InterruptedSentence(PatchJournal journal, string localTime)
    {
        string operation = OperationWords(journal.Operation);
        return journal.BackupId is null
            ? string.Format(InterruptedWithoutBackup, operation, localTime)
            : string.Format(InterruptedWithBackup, operation, localTime, journal.BackupId);
    }

    // The words a sentence uses for an operation ("repair", "remove patch", "roll back", "deploy").
    public static string OperationWords(PatchOperation operation) => operation switch
    {
        PatchOperation.Repair => "repair",
        PatchOperation.RemovePatch => "remove patch",
        PatchOperation.Rollback => "roll back",
        _ => "deploy",
    };

    // Row 3: the launcher's own re-patch of this original, by the patcher it ships, gave the live DLL, and the live helper is the helper it ships.
    private static PatchStatus? RecordProof(PatchEvidence evidence, TimeZoneInfo zone)
    {
        string? live = evidence.LiveSha256;
        if (live is null || HashRules.Same(live, evidence.OriginalSha256) || !HashRules.Same(evidence.HelperSha256, evidence.ShippedHelperSha256))
        {
            return null;
        }
        PatchVerifyRecord? record = ShippedRecords(evidence)
            .Where(entry => HashRules.Same(entry.HelperSha256, evidence.ShippedHelperSha256))
            .OrderByDescending(entry => entry.VerifiedUtc)
            .FirstOrDefault();
        if (record is null)
        {
            return null;
        }
        return new PatchStatus(
            PatchState.PatchedVerified, string.Format(RecordVerifiedReason, Shown(record.VerifiedUtc, zone)), live, evidence.OriginalSha256,
            record.PatchedSha256, evidence.HelperSha256, record.Counts, null, record.VerifiedUtc);
    }

    // Records of this original by the shipped patcher whose fresh patch is the live DLL.
    private static IEnumerable<PatchVerifyRecord> ShippedRecords(PatchEvidence evidence)
    {
        return (evidence.VerifyRecords ?? [])
            .Where(record => HashRules.Same(record.OriginalSha256, evidence.OriginalSha256) && HashRules.Same(record.PatchedSha256, evidence.LiveSha256))
            .Where(record => HashRules.Same(record.PatcherSha256, evidence.ShippedPatcherSha256));
    }

    // Row 4: the Phase 1 table, unchanged.
    private static PatchStatus PhaseOneDecide(PatchEvidence evidence, string? proofProblemOverride)
    {
        string? problem = proofProblemOverride ?? ProofProblem(evidence);
        string? verified = problem is null ? evidence.StagedSha256 : null;
        (PatchState state, string reason) = Classify(evidence, problem);
        return new PatchStatus(
            state, reason, evidence.LiveSha256, evidence.OriginalSha256, verified, evidence.HelperSha256, evidence.NewestRun?.Counts,
            state == PatchState.PatchedVerified ? evidence.NewestRun?.Name : null);
    }

    // Row 4b (Phase 5): a Phase 1 proof of a build whose helper is not the helper this launcher ships is an earlier patch build (the restoration's
    // staging was made before this launcher's patcher and helper): patched_outdated until Repair puts the current patch in place. Unchanged when the
    // shipped helper is unknown or is the live one.
    private static PatchStatus Superseded(PatchEvidence evidence, PatchStatus status)
    {
        bool superseded = status.State == PatchState.PatchedVerified && evidence.ShippedHelperSha256 is not null
            && !HashRules.Same(evidence.HelperSha256, evidence.ShippedHelperSha256);
        return superseded ? status with { State = PatchState.PatchedOutdated, Reason = SupersededReason, VerifiedSha256 = null, ProofRun = null } : status;
    }

    // Row 5, in order: a shipped-patcher record of the live DLL with the wrong or no helper; then a record of the live DLL by another patcher build.
    private static PatchStatus Sharpen(PatchEvidence evidence, PatchStatus status)
    {
        PatchVerifyRecord? shipped = ShippedRecords(evidence).OrderByDescending(record => record.VerifiedUtc).FirstOrDefault();
        if (shipped is not null && !HashRules.Same(evidence.HelperSha256, evidence.ShippedHelperSha256))
        {
            string reason = evidence.HelperSha256 is null ? RecordHelperMissingReason : RecordHelperOtherReason;
            return status with { State = PatchState.PatchedOutdated, Reason = reason, Counts = shipped.Counts };
        }
        PatchVerifyRecord? other = (evidence.VerifyRecords ?? [])
            .Where(record => HashRules.Same(record.OriginalSha256, evidence.OriginalSha256) && HashRules.Same(record.PatchedSha256, evidence.LiveSha256))
            .FirstOrDefault(record => !HashRules.Same(record.PatcherSha256, evidence.ShippedPatcherSha256));
        return other is null ? status : status with { State = PatchState.PatchedOutdated, Reason = OtherPatcherReason, Counts = other.Counts };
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
        if (HashRules.Same(live, evidence.OriginalSha256))
        {
            return (PatchState.Original, OriginalReason + (evidence.HelperSha256 is null ? string.Empty : HelperLeftNote));
        }
        if (HashRules.Same(live, evidence.StagedSha256))
        {
            return problem is null
                ? (PatchState.PatchedVerified, string.Format(VerifiedReason, evidence.NewestRun?.Name))
                : (PatchState.PatchedOutdated, StagedUnprovenReason + suffix);
        }
        bool known = evidence.KnownBuildSha256s.Any(hash => HashRules.Same(hash, live) && !HashRules.Same(hash, evidence.OriginalSha256) && !HashRules.Same(hash, evidence.StagedSha256));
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

    private static string Shown(DateTimeOffset time, TimeZoneInfo zone)
    {
        return TimeZoneInfo.ConvertTime(time, zone).ToString(TimeFormat, CultureInfo.InvariantCulture);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/PatchActions.cs and launcher/Core/Actions/BackupActions.cs)
}
