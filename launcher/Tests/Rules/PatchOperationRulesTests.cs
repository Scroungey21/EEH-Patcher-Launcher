// FILE: launcher/Tests/Rules/PatchOperationRulesTests.cs
// WHAT: Tests the patch operation rules: every way a patcher run is not clean (not started, exit code, no report, failed patches, another original, IL check, no DLL), when a run is recorded, the verify verdict, the record merge, the output-folder overlap in both directions (the real Managed too), stale work folders, which journal is written back, and the failure sentences.
// ROLE: Tests
// TALKS TO: launcher/Core/Rules/PatchOperationRules.cs, launcher/Core/Shapes/PatchCounts.cs, launcher/Core/Shapes/PatchJournal.cs, launcher/Core/Shapes/PatchOperation.cs, launcher/Core/Shapes/PatchOutcome.cs, launcher/Core/Shapes/PatchVerifyRecord.cs, launcher/Core/Shapes/PatcherRun.cs, launcher/Core/Shapes/VerifyResult.cs

using EEH.Core.Rules;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public class PatchOperationRulesTests
{
    private const string Original = "B1FE16AB";
    private const string Fresh = "7DEA6F83";
    private const string Patcher = "D57A81E7";
    private const string Helper = "C445E6ED";
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 14, 3, 1, TimeSpan.Zero);

    private static readonly PatchOutcome[] CleanPatches =
        [new("Patch_A", "applied", null), new("Patch_B", "applied", null), new("Patch_C", "no-op", null)];

    private static PatcherRun Clean() => new(true, 0, "[validate] all branch/switch/handler targets present", CleanPatches, Original.ToLowerInvariant(), Fresh, true, Patcher, null);

    [Fact]
    public void ACleanRunHasNoProblem()
    {
        Assert.Null(PatchOperationRules.RunProblem(Clean(), Original));
    }

    [Fact]
    public void EachUncleanRunSaysWhy()
    {
        Assert.Equal("no program", PatchOperationRules.RunProblem(Clean() with { Started = false, Problem = "no program" }, Original));
        Assert.Equal("IlPatcher could not be started.", PatchOperationRules.RunProblem(Clean() with { Started = false }, Original));
        Assert.Equal("IlPatcher stopped with exit code 2: usage.", PatchOperationRules.RunProblem(Clean() with { ExitCode = 2, Problem = "usage." }, Original));
        Assert.Equal("IlPatcher wrote no readable patch_report.json.", PatchOperationRules.RunProblem(Clean() with { Patches = null }, Original));
        Assert.Equal("IlPatcher's report names a different original than Assembly-CSharp.dll.orig.", PatchOperationRules.RunProblem(Clean(), "OTHER"));
        Assert.Equal("IlPatcher's IL validation did not pass.", PatchOperationRules.RunProblem(Clean() with { IlValid = false }, Original));
        Assert.Equal("IlPatcher wrote no Assembly-CSharp.dll.", PatchOperationRules.RunProblem(Clean() with { OutputSha256 = null }, Original));
    }

    [Fact]
    public void FailedPatchesAreNamedAtMostFive()
    {
        PatchOutcome[] failed = Enumerable.Range(1, 7).Select(number => new PatchOutcome($"Patch_{number}", "failed", number == 1 ? "no method" : null)).ToArray();

        string? problem = PatchOperationRules.RunProblem(Clean() with { Patches = failed }, Original);
        string? crashed = PatchOperationRules.RunProblem(Clean() with { ExitCode = -532462766, Patches = failed[..1] }, Original);

        Assert.Equal("IlPatcher reports failed patches: Patch_1 (no method), Patch_2, Patch_3, Patch_4, Patch_5 and 2 more.", problem);
        Assert.Equal("IlPatcher stopped with exit code -532462766: Patch_1 (no method).", crashed);
    }

    [Fact]
    public void OnlyACleanRunWithAKnownPatcherAndHelperIsRecorded()
    {
        Assert.True(PatchOperationRules.IsRecordable(Clean(), Original, Helper));
        Assert.False(PatchOperationRules.IsRecordable(Clean() with { PatcherSha256 = null }, Original, Helper));
        Assert.False(PatchOperationRules.IsRecordable(Clean(), Original, null));
        Assert.Null(PatchOperationRules.RecordOf(Clean() with { IlValid = false }, Original, Helper, Now));
    }

    [Fact]
    public void TheRecordHoldsUpperCaseHashesTheCountsAndTheTime()
    {
        PatchVerifyRecord record = PatchOperationRules.RecordOf(Clean() with { OutputSha256 = "7dea6f83" }, "b1fe16ab", "c445e6ed", Now)!;

        Assert.Equal(new PatchVerifyRecord(Original, Patcher, Fresh, Helper, new PatchCounts(3, 2, 1, 0), Now), record);
    }

    [Fact]
    public void ANewRecordReplacesTheOneOfTheSameOriginalAndPatcher()
    {
        var older = new PatchVerifyRecord(Original, Patcher, "OLD", Helper, new PatchCounts(1, 1, 0, 0), Now.AddDays(-1));
        var otherPatcher = new PatchVerifyRecord(Original, "OTHER", Fresh, Helper, new PatchCounts(1, 1, 0, 0), Now.AddDays(-2));
        var newer = new PatchVerifyRecord(Original.ToLowerInvariant(), Patcher.ToLowerInvariant(), Fresh, Helper, new PatchCounts(3, 2, 1, 0), Now);

        IReadOnlyList<PatchVerifyRecord> records = PatchOperationRules.WithRecord([older, otherPatcher], newer);

        Assert.Equal([otherPatcher, newer], records);
    }

    [Fact]
    public void TheVerdictComparesTheFreshPatchAndTheHelper()
    {
        VerifyResult same = PatchOperationRules.Verdict(Clean(), Original, Fresh.ToLowerInvariant(), Helper, Helper, null, 12.345);
        VerifyResult different = PatchOperationRules.Verdict(Clean(), Original, "LIVE", Helper, null, "C:\\out", 1);
        VerifyResult crashed = PatchOperationRules.Verdict(Clean() with { ExitCode = 1, OutputSha256 = null, Patches = null }, Original, Fresh, Helper, Helper, null, 1);

        Assert.True(same.PatchedMatchesLive && same.HelperMatchesLive && same.PatcherRan && same.IlValid);
        Assert.Equal(new PatchCounts(3, 2, 1, 0), same.Counts);
        Assert.Equal(12.3, same.Seconds);
        Assert.False(different.PatchedMatchesLive);
        Assert.False(different.HelperMatchesLive);
        Assert.Equal("C:\\out", different.OutputFolder);
        Assert.False(crashed.PatcherRan);
        Assert.False(crashed.PatchedMatchesLive);
        Assert.Null(crashed.Counts);
        Assert.Empty(crashed.Patches);
    }

    [Theory]
    [InlineData("C:\\Game\\epic_Data\\out", "C:\\Game\\epic_Data\\out", true)]
    [InlineData("C:\\Game\\epic_Data", "C:\\Game\\epic_Data", true)]
    [InlineData("C:\\Game", "C:\\Game", true)]
    [InlineData("C:\\Out", "C:\\Game\\epic_Data\\Managed", true)]
    [InlineData("C:\\Out", "C:\\Out", false)]
    [InlineData("C:\\Game\\epic_Data2", "C:\\Game\\epic_Data2", false)]
    [InlineData("C:\\Out", "D:\\Real\\Managed", true)]
    [InlineData("C:\\Out", "D:\\Real\\Managed\\deeper", true)]
    [InlineData("C:\\Out", "D:\\Real\\Managed2", false)]
    public void TheOutputFolderMayNotOverlapEpicDataOrTheRealManagedEitherWay(string output, string outputFinal, bool refused)
    {
        // The game's folders as the action passes them: epic_Data and Managed, each as given and as resolved (here Managed is a junction to D:\Real\Managed).
        string[] gameFolders = ["C:\\Game\\epic_Data", "C:\\Game\\epic_Data", "C:\\Game\\epic_Data\\Managed", "D:\\Real\\Managed"];

        string? problem = PatchOperationRules.OutputFolderProblem(output, outputFinal, gameFolders);

        Assert.Equal(refused, problem is not null);
    }

    [Theory]
    [InlineData("work-20261206-135000-0123abcd", true)]
    [InlineData("work-20261206-135301-0123abcd", false)]
    [InlineData("work-20261206-140300-0123abcd", false)]
    [InlineData("work-20261206-135000-0123ABCD", false)]
    [InlineData("work-20261306-135000-0123abcd", false)]
    [InlineData("work-keep", false)]
    [InlineData("notwork-20261206-135000-0123abcd", false)]
    public void OnlyAWellFormedWorkFolderOlderThanTenMinutesIsStale(string name, bool stale)
    {
        Assert.Equal(stale, PatchOperationRules.IsStaleWorkFolder(name, new DateTime(2026, 12, 6, 14, 3, 1)));
    }

    [Fact]
    public void AnEarlierJournalIsWrittenBackUnlessThisOperationSucceededOnItsInstall()
    {
        var prior = new PatchJournal(PatchOperation.Repair, "C:\\Game", "20261206_140301", "writing", Now, 7, []);

        Assert.Null(PatchOperationRules.JournalToRestore(null, false, false));
        Assert.Null(PatchOperationRules.JournalToRestore(prior, true, true));
        Assert.Same(prior, PatchOperationRules.JournalToRestore(prior, true, false));
        Assert.Same(prior, PatchOperationRules.JournalToRestore(prior, false, true));
        Assert.Same(prior, PatchOperationRules.JournalToRestore(prior, false, false));
    }

    [Fact]
    public void TheFailureSentenceSaysWhetherTheFilesWerePutBack()
    {
        Assert.Equal("X is wrong. The files were put back from backup 20261206_140301.", PatchOperationRules.FailureSentence("X is wrong.", "20261206_140301", true));
        Assert.Equal("X is wrong. The files could not be put back; roll back to backup 20261206_140301.", PatchOperationRules.FailureSentence("X is wrong.", "20261206_140301", false));
    }
}
