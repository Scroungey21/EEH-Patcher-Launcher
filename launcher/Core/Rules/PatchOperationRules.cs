// FILE: launcher/Core/Rules/PatchOperationRules.cs
// WHAT: Pure decisions of verify, repair, remove-patch and rollback (BUILD_PROMPT 5.2, 6.5): the progress step names, whether an IlPatcher run may be used (and why not), the verify verdict, the verify record it leaves and how records are merged, which output folders verify may write, which work folders a killed run left, which journal stays after an operation, and the sentences of a failed write.
// ROLE: Rules
// TALKS TO: launcher/Core/Rules/ArtRules.cs, launcher/Core/Rules/HashRules.cs, launcher/Core/Rules/PatchStateRules.cs, launcher/Core/Shapes/PatchCounts.cs, launcher/Core/Shapes/PatchJournal.cs, launcher/Core/Shapes/PatchOutcome.cs, launcher/Core/Shapes/PatcherRun.cs, launcher/Core/Shapes/PatchVerifyRecord.cs, launcher/Core/Shapes/VerifyResult.cs
// EDIT HERE: the step names are the constants in SETUP (the CLI prints them; restoration/tools/eeh/core.py and the Game files screen read them); RunProblem lists its checks in order.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using System.Text.RegularExpressions;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class PatchOperationRules
{
    public const string Patching = "patching";
    public const string Comparing = "comparing";
    public const string CheckingBackup = "checking-backup";
    public const string BackingUp = "backing-up";
    public const string Writing = "writing";
    public const string Verifying = "verifying";
    public const string Restoring = "restoring";
    private const string FailedStatus = PatchStateRules.FailedStatus;
    private const int ListedFailures = 5;
    private const string WorkStampFormat = "yyyyMMdd-HHmmss";
    private static readonly Regex WorkFolderPattern = new(@"^work-(?<stamp>\d{8}-\d{6})-[0-9a-f]{8}$");
    private static readonly TimeSpan StaleWorkAge = TimeSpan.FromMinutes(10);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // Null when the run gave a usable fresh patch of this original: it started, exited 0, wrote a readable report with no failed patch for this original,
    // printed the IL validation line and wrote a DLL. Otherwise the first problem, in plain words.
    public static string? RunProblem(PatcherRun run, string originalSha256)
    {
        if (!run.Started)
        {
            return run.Problem ?? "IlPatcher could not be started.";
        }
        string failures = FailedNames(run.Patches);
        if (run.ExitCode != 0)
        {
            return $"IlPatcher stopped with exit code {run.ExitCode}{(failures.Length > 0 ? $": {failures}" : run.Problem is null ? "." : $": {run.Problem}")}";
        }
        if (run.Patches is null)
        {
            return "IlPatcher wrote no readable patch_report.json.";
        }
        if (failures.Length > 0)
        {
            return $"IlPatcher reports failed patches: {failures}";
        }
        if (!string.Equals(run.SourceSha256, originalSha256, StringComparison.OrdinalIgnoreCase))
        {
            return "IlPatcher's report names a different original than Assembly-CSharp.dll.orig.";
        }
        if (!run.IlValid)
        {
            return "IlPatcher's IL validation did not pass.";
        }
        return run.OutputSha256 is null ? "IlPatcher wrote no Assembly-CSharp.dll." : null;
    }

    // "Patch_A (reason), Patch_B." for at most a few failed patches; empty when none failed.
    private static string FailedNames(IReadOnlyList<PatchOutcome>? patches)
    {
        var failed = (patches ?? []).Where(patch => patch.Status == FailedStatus).ToList();
        if (failed.Count == 0)
        {
            return string.Empty;
        }
        IEnumerable<string> named = failed.Take(ListedFailures).Select(patch => patch.Error is null ? patch.Name : $"{patch.Name} ({patch.Error})");
        string more = failed.Count > ListedFailures ? $" and {failed.Count - ListedFailures} more" : string.Empty;
        return string.Join(", ", named) + more + ".";
    }

    // A run is recorded as evidence only when RunProblem finds nothing and the patcher and the reference helper are known.
    public static bool IsRecordable(PatcherRun run, string originalSha256, string? helperReferenceSha256)
    {
        return RunProblem(run, originalSha256) is null && run.PatcherSha256 is not null && helperReferenceSha256 is not null;
    }

    // The verify verdict: the fresh patch compared byte for byte (by SHA-256) with the live DLL, the live helper with the reference helper.
    public static VerifyResult Verdict(
        PatcherRun run, string originalSha256, string? liveSha256, string? helperReferenceSha256, string? helperLiveSha256, string? outputFolder, double seconds)
    {
        bool ran = run.Started && run.ExitCode == 0 && run.OutputSha256 is not null;
        PatchCounts? counts = run.Patches is null ? null : PatchStateRules.CountPatches(run.Patches.Select(patch => patch.Status));
        return new VerifyResult(
            originalSha256, run.PatcherSha256, run.OutputSha256, liveSha256, HashRules.Same(run.OutputSha256, liveSha256),
            helperReferenceSha256, helperLiveSha256, HashRules.Same(helperReferenceSha256, helperLiveSha256), ran, run.IlValid, counts,
            run.Patches ?? [], outputFolder, Math.Round(seconds, 1));
    }

    // The record a recordable run leaves (now is passed in); null when the run is not recordable.
    public static PatchVerifyRecord? RecordOf(PatcherRun run, string originalSha256, string? helperReferenceSha256, DateTimeOffset now)
    {
        if (!IsRecordable(run, originalSha256, helperReferenceSha256))
        {
            return null;
        }
        PatchCounts counts = PatchStateRules.CountPatches(run.Patches!.Select(patch => patch.Status));
        return new PatchVerifyRecord(
            originalSha256.ToUpperInvariant(), run.PatcherSha256!.ToUpperInvariant(), run.OutputSha256!.ToUpperInvariant(),
            helperReferenceSha256!.ToUpperInvariant(), counts, now);
    }

    // The records with this one added; an older record with the same (original, patcher) key is replaced.
    public static IReadOnlyList<PatchVerifyRecord> WithRecord(IReadOnlyList<PatchVerifyRecord> records, PatchVerifyRecord record)
    {
        return records
            .Where(entry => !(HashRules.Same(entry.OriginalSha256, record.OriginalSha256) && HashRules.Same(entry.PatcherSha256, record.PatcherSha256)))
            .Append(record)
            .ToList();
    }

    // Null when verify may write into this output folder; a refusal when the folder, as written or with links resolved, is, lies in or holds any of the
    // game folders the caller passes: epic_Data and epic_Data\Managed, each as written and resolved. Managed is passed on its own because a Managed
    // folder that is a junction resolves outside epic_Data, and IlPatcher deletes the Assembly-CSharp.dll of its output folder before it runs.
    public static string? OutputFolderProblem(string outputFolder, string outputFolderFinal, IReadOnlyList<string> gameFolders)
    {
        bool overlaps = gameFolders.Any(folder => ArtRules.Overlaps(outputFolder, folder) || ArtRules.Overlaps(outputFolderFinal, folder));
        return overlaps ? $"The output folder {outputFolder} overlaps the game's epic_Data or Managed folder; verify never writes there." : null;
    }

    // True when a patch\work-<yyyyMMdd-HHmmss>-<hex> folder was made more than StaleWorkAge before now (local time, passed in): its run was killed (a live
    // run ends within IlPatcher's limit of 300 s), so it may be deleted. A name of another form is never stale, so it is never deleted.
    public static bool IsStaleWorkFolder(string name, DateTime localNow)
    {
        Match match = WorkFolderPattern.Match(name);
        return match.Success
            && DateTime.TryParseExact(match.Groups["stamp"].Value, WorkStampFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime made)
            && localNow - made > StaleWorkAge;
    }

    // The journal to write back once an operation ends without leaving its own (it succeeded, or it changed nothing, or it put the files back): the journal that
    // was there before it, unless the operation succeeded on that same install (its files are now in a known state). Null: delete the journal.
    public static PatchJournal? JournalToRestore(PatchJournal? prior, bool priorIsThisInstall, bool succeeded)
    {
        return prior is null || (succeeded && priorIsThisInstall) ? null : prior;
    }

    // The message of a failed write or check, ending with what happened to the files (put back from the backup, or not).
    public static string FailureSentence(string problem, string backupId, bool restored)
    {
        return restored
            ? $"{problem} The files were put back from backup {backupId}."
            : $"{problem} The files could not be put back; roll back to backup {backupId}.";
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/PatchActions.cs and launcher/Core/Actions/PatchWriteActions.cs)
}
