// FILE: launcher/Tests/Rules/PatchStateRulesTests.cs
// WHAT: Tests the patch-state rules: one test per state of the BUILD_PROMPT 7.4 table, every way the read-only proof can fail (the checks, the report, the original, the write times, the helper), the plain install without .orig, the reviewers' forged runs, the newest verify run (never one dated in the future) and the patch counts.
// ROLE: Tests
// TALKS TO: launcher/Core/Rules/PatchStateRules.cs, launcher/Core/Shapes/PatchCounts.cs, launcher/Core/Shapes/PatchEvidence.cs, launcher/Core/Shapes/PatchState.cs, launcher/Core/Shapes/PatchStatus.cs, launcher/Core/Shapes/VerifyRun.cs

using EEH.Core.Rules;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public class PatchStateRulesTests
{
    private const string Original = "B1FE16AB7CD4E50645F21EAC5E01959625D7B4AE07B2433C250B3669CF5DE3B2";
    private const string Staged = "7DEA6F83B04B54EB65CA92E80D67BA65444B22EDA580584596F95BC01DBC04CC";
    private const string Earlier = "722341E5D12A0BEADC3B5FC9CE5F019C5D7698C96D5F0C5ECB1270B5EA2E59F3";
    private const string Unknown = "0000000000000000000000000000000000000000000000000000000000000000";
    private const string Helper = "C445E6ED772199D7C0B6B98909D57B9F4E61FFA2E14CF24A25154FAA4C18A235";
    private const string RunName = "20261205_193835_verify_build";
    private static readonly PatchCounts Counts = new(82, 81, 1, 0);
    private static readonly DateTimeOffset StagedTime = new(2026, 12, 5, 19, 38, 49, 755, TimeSpan.Zero);   // the real staged DLL
    private static readonly DateTimeOffset ReportTime = new(2026, 12, 5, 19, 38, 49, 793, TimeSpan.Zero);   // the real staged report
    private static readonly DateTimeOffset ResultTime = new(2026, 12, 5, 19, 38, 55, 316, TimeSpan.Zero);   // the real run's result.json
    private static readonly DateTime Now = new(2026, 12, 6, 12, 0, 0);

    private static VerifyRun PassingRun()
    {
        var checks = new Dictionary<string, bool>
        {
            ["patcher_build"] = true, ["helper_build"] = true, ["patcher_ran"] = true,
            ["il_valid"] = true, ["patched_matches_live"] = true, ["helper_matches_live"] = true,
        };
        return new VerifyRun(RunName, checks, Counts, Original, true, null, ResultTime);
    }

    // Today's real evidence: live = staged, the staged hash is also in a deploy backup, the baseline holds an earlier build, the staged helper is the live one,
    // and the staged DLL, its report and result.json carry the real write times.
    private static PatchEvidence Evidence(string? live, VerifyRun? run = null, string? staged = Staged) =>
        new(live, Original, Helper, staged, run ?? PassingRun(), [Earlier, Staged, Original], Helper, StagedTime, ReportTime);

    [Fact]
    public void NoLiveDllIsNotFound()
    {
        PatchStatus status = PatchStateRules.Decide(Evidence(null));

        Assert.Equal(PatchState.NotFound, status.State);
        Assert.Equal("There is no Assembly-CSharp.dll in epic_Data\\Managed.", status.Reason);
    }

    [Fact]
    public void TheOriginalHashInAnyCaseIsOriginal()
    {
        PatchStatus status = PatchStateRules.Decide(Evidence(Original.ToLowerInvariant()));

        Assert.Equal(PatchState.Original, status.State);
        Assert.StartsWith("Assembly-CSharp.dll is the original game file", status.Reason);
    }

    [Fact]
    public void TheProvedStagedHashIsPatchedVerified()
    {
        PatchStatus status = PatchStateRules.Decide(Evidence(Staged));

        Assert.Equal(PatchState.PatchedVerified, status.State);
        Assert.Equal($"Assembly-CSharp.dll is the build that verify run {RunName} made from the original, and EEHOffline.dll is the helper it built (a read-only check of the restoration's records; Phase 2 re-patches to verify).", status.Reason);
        Assert.Equal(Staged, status.VerifiedSha256);
        Assert.Equal(RunName, status.ProofRun);
        Assert.Equal(Counts, status.Counts);
        Assert.Equal(Helper, status.HelperSha256);
        Assert.Equal(Original, status.OriginalSha256);
    }

    [Fact]
    public void AnEarlierKnownBuildIsPatchedOutdated()
    {
        PatchStatus status = PatchStateRules.Decide(Evidence(Earlier));

        Assert.Equal(PatchState.PatchedOutdated, status.State);
        Assert.Equal("Assembly-CSharp.dll is an earlier patched build, not the current patcher output.", status.Reason);
        Assert.Equal(Staged, status.VerifiedSha256);
        Assert.Null(status.ProofRun);
    }

    [Fact]
    public void AnUnknownHashIsModified()
    {
        PatchStatus status = PatchStateRules.Decide(Evidence(Unknown));

        Assert.Equal(PatchState.Modified, status.State);
        Assert.Equal("Assembly-CSharp.dll matches no known build.", status.Reason);
    }

    [Fact]
    public void WithoutProofTheStagedHashIsOutdatedNeverVerified()
    {
        VerifyRun failing = PassingRun() with { Checks = new Dictionary<string, bool> { ["patcher_ran"] = true, ["patched_matches_live"] = false } };

        PatchStatus status = PatchStateRules.Decide(Evidence(Staged, failing));

        Assert.Equal(PatchState.PatchedOutdated, status.State);
        Assert.Equal($"Assembly-CSharp.dll matches the restoration's staged build, but it is not proved: The newest verify run, {RunName}, did not pass every check (patched_matches_live).", status.Reason);
        Assert.Null(status.VerifiedSha256);
        Assert.Null(status.ProofRun);
        Assert.Equal(Counts, status.Counts);
    }

    [Fact]
    public void WithoutProofAnUnknownHashIsModifiedWithTheReason()
    {
        PatchStatus status = PatchStateRules.Decide(new PatchEvidence(Unknown, Original, Helper, null, null, []), PatchStateRules.NoRestorationFolder);

        Assert.Equal(PatchState.Modified, status.State);
        Assert.Equal("Assembly-CSharp.dll matches no known build. " + PatchStateRules.NoRestorationFolder, status.Reason);
        Assert.Contains("Phase 2", status.Reason);
    }

    public static TheoryData<string, string> ProofFailures() => new()
    {
        { "no run", "No verify run was found in the restoration folder." },
        { "a false check", $"The newest verify run, {RunName}, did not pass every check (il_valid)." },
        { "no patcher_ran", $"The newest verify run, {RunName}, did not pass every check." },
        { "no checks", $"The newest verify run, {RunName}, did not pass every check." },
        { "failed patches", $"The newest verify run, {RunName}, reports failed patches." },
        { "no report", $"The newest verify run, {RunName}, reports failed patches." },
        { "report differs", $"The staged build is not the output of the newest verify run, {RunName}." },
        { "source differs", $"The newest verify run, {RunName}, patched a different original." },
        { "staged missing", "The staged build is missing." },
        { "staged written later", $"The staged build was not written together with the report of verify run {RunName}, so it may not be that run's output." },
        { "staged after result", $"The staged build was not written together with the report of verify run {RunName}, so it may not be that run's output." },
        { "no times", $"The staged build was not written together with the report of verify run {RunName}, so it may not be that run's output." },
        { "helper missing", "EEHOffline.dll, the helper the patched build needs, is missing from epic_Data\\Managed." },
        { "staged helper missing", "The helper the verify run built is missing from restoration\\staging\\helper-bin." },
        { "helper differs", "EEHOffline.dll is not the helper the verify run built." },
    };

    [Theory]
    [MemberData(nameof(ProofFailures))]
    public void EachProofFailureHasItsSentence(string failure, string sentence)
    {
        VerifyRun run = PassingRun();
        var evidence = failure switch
        {
            "no run" => Evidence(Staged) with { NewestRun = null },
            "a false check" => Evidence(Staged, run with { Checks = new Dictionary<string, bool>(run.Checks) { ["il_valid"] = false } }),
            "no patcher_ran" => Evidence(Staged, run with { Checks = new Dictionary<string, bool> { ["patched_matches_live"] = true } }),
            "no checks" => Evidence(Staged, run with { Checks = new Dictionary<string, bool>() }),
            "failed patches" => Evidence(Staged, run with { Counts = new PatchCounts(82, 80, 1, 1) }),
            "no report" => Evidence(Staged, run with { Counts = null }),
            "report differs" => Evidence(Staged, run with { ReportMatchesStaging = false }),
            "source differs" => Evidence(Staged, run with { SourceSha256 = Unknown }),
            "staged missing" => Evidence(Staged, run, staged: null),
            "staged written later" => Evidence(Staged) with { StagedWrittenUtc = ReportTime.AddMinutes(10) },
            "staged after result" => Evidence(Staged) with { StagedWrittenUtc = ResultTime.AddMinutes(1), StagedReportWrittenUtc = ResultTime.AddMinutes(1) },
            "no times" => Evidence(Staged) with { StagedWrittenUtc = null },
            "helper missing" => Evidence(Staged) with { HelperSha256 = null },
            "staged helper missing" => Evidence(Staged) with { StagedHelperSha256 = null },
            _ => Evidence(Staged) with { HelperSha256 = Unknown },
        };

        Assert.Equal(sentence, PatchStateRules.ProofProblem(evidence));
        Assert.NotEqual(PatchState.PatchedVerified, PatchStateRules.Decide(evidence).State);
    }

    [Fact]
    public void TheTrueProofHasNoProblem()
    {
        Assert.Null(PatchStateRules.ProofProblem(Evidence(Staged)));
    }

    // A plain Steam install: no .orig, no helper, no restoration folder. Not alarming "modified": original, with the reason saying it is not proved.
    [Fact]
    public void APlainInstallWithoutOrigOrHelperIsOriginalUnproven()
    {
        PatchStatus status = PatchStateRules.Decide(new PatchEvidence(Unknown, null, null, null, null, []), PatchStateRules.NoRestorationFolder);

        Assert.Equal(PatchState.Original, status.State);
        Assert.StartsWith("The offline patch is not applied, or the original copy needed to check it is missing", status.Reason);
    }

    // Without .orig but with a helper something was deployed: an unknown main DLL is modified, and the reason says there was nothing to compare with.
    [Fact]
    public void WithoutOrigButWithAHelperAnUnknownHashIsModified()
    {
        PatchStatus status = PatchStateRules.Decide(new PatchEvidence(Unknown, null, Helper, null, null, []), PatchStateRules.NoRestorationFolder);

        Assert.Equal(PatchState.Modified, status.State);
        Assert.Equal("Assembly-CSharp.dll matches no known build. There is no Assembly-CSharp.dll.orig to compare it with. " + PatchStateRules.NoRestorationFolder, status.Reason);
    }

    // The newest run failed a check that is not about the DLL (helper_matches_live needs ilspycmd): live = staged is still named as the staged build.
    [Fact]
    public void LiveEqualToStagedWithAFailedHelperCheckIsOutdatedAndSaysWhy()
    {
        VerifyRun run = PassingRun();
        VerifyRun failing = run with { Checks = new Dictionary<string, bool>(run.Checks) { ["helper_matches_live"] = false } };

        PatchStatus status = PatchStateRules.Decide(Evidence(Staged, failing));

        Assert.Equal(PatchState.PatchedOutdated, status.State);
        Assert.Equal($"Assembly-CSharp.dll matches the restoration's staged build, but it is not proved: The newest verify run, {RunName}, did not pass every check (helper_matches_live).", status.Reason);
    }

    // The reviewers' fake-forge: an arbitrary DLL copied into staging next to a copied report, with no helper. It must never read as verified.
    [Fact]
    public void AForgedStagingWithoutTheHelperIsNotVerified()
    {
        PatchEvidence forged = new(Unknown, Original, null, Unknown, PassingRun(), [], null, StagedTime.AddDays(1), ReportTime);

        PatchStatus status = PatchStateRules.Decide(forged);

        Assert.Equal(PatchState.PatchedOutdated, status.State);
        Assert.Null(status.VerifiedSha256);
        Assert.Null(status.ProofRun);
    }

    // A run folder named for 2099 must not become "newest" and hide the real run.
    [Fact]
    public void AVerifyRunDatedInTheFutureIsIgnored()
    {
        Assert.Equal(RunName, PatchStateRules.NewestVerifyRun([RunName, "20990101_000000_verify_build"], Now));
    }

    [Fact]
    public void TheNewestVerifyRunIsTheLatestNameThatMatches()
    {
        string[] names = ["20261205_193835_verify_build", "20261205_194627_saveload_reset", "20261205_193806_verify_build", "_guardtest", "20261205_999999_verify_build_old"];

        Assert.Equal("20261205_193835_verify_build", PatchStateRules.NewestVerifyRun(names, Now));
        Assert.Null(PatchStateRules.NewestVerifyRun(["_guardtest"], Now));
    }

    [Fact]
    public void CountsComeFromTheStatuses()
    {
        string[] statuses = [.. Enumerable.Repeat("applied", 81), "no-op", "failed", "skipped"];

        Assert.Equal(new PatchCounts(84, 81, 1, 1), PatchStateRules.CountPatches(statuses));
    }
}
