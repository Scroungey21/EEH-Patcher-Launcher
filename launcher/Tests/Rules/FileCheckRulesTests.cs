// FILE: launcher/Tests/Rules/FileCheckRulesTests.cs
// WHAT: Tests the check-files rules: file owners, the unchanged, changed and missing comparison, the split into expected, volatile and unexpected, the newest baseline and the manifest checks.
// ROLE: Tests
// TALKS TO: launcher/Core/Rules/FileCheckRules.cs, launcher/Core/Shapes/BaselineEntry.cs, launcher/Core/Shapes/FileCheckResult.cs, launcher/Core/Shapes/FileDifference.cs, launcher/Core/Shapes/FileDifferenceKind.cs, launcher/Core/Shapes/FileOwner.cs, launcher/Core/Shapes/ModFileCheck.cs, launcher/Core/Shapes/ModFileCheckState.cs, launcher/Core/Shapes/DeployedOwner.cs

using EEH.Core.Rules;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public class FileCheckRulesTests
{
    private const string HashA = "722341E5D12A0BEADC3B5FC9CE5F019C5D7698C96D5F0C5ECB1270B5EA2E59F3";
    private const string HashB = "7DEA6F83B04B54EB65CA92E80D67BA65444B22EDA580584596F95BC01DBC04CC";
    private static readonly IReadOnlyDictionary<string, string?> NoMods = new Dictionary<string, string?>();
    private static readonly DateTime Now = new(2026, 12, 6, 12, 0, 0);

    [Theory]
    [InlineData("epic_Data/Managed/Assembly-CSharp.dll", FileOwner.Patch)]
    [InlineData("EPIC_DATA/managed/eehoffline.DLL", FileOwner.Patch)]
    [InlineData(@"epic_Data\Managed\EEHOffline.dll", FileOwner.Patch)]
    [InlineData("epic_Data/output_log.txt", FileOwner.GameLog)]
    [InlineData("epic_Data/Managed/Assembly-CSharp.dll.orig", FileOwner.Unowned)]
    [InlineData("epic.exe", FileOwner.Unowned)]
    public void EachFileHasItsOwner(string path, FileOwner owner)
    {
        Assert.Equal(owner, FileCheckRules.OwnerOf(path, NoMods));
    }

    [Fact]
    public void AModFileIsOwnedByTheMod()
    {
        Assert.Equal(FileOwner.Mod, FileCheckRules.OwnerOf("epic_Data/sharedassets2.assets", new Dictionary<string, string?> { [@"EPIC_DATA\sharedassets2.assets"] = HashB }));
    }

    [Fact]
    public void TheSameHashInAnotherCaseIsUnchanged()
    {
        var entry = new BaselineEntry("epic.exe", 10, HashA);

        Assert.Null(FileCheckRules.Compare(entry, HashA.ToLowerInvariant(), 10, true, FileOwner.Unowned));
    }

    [Fact]
    public void ADifferentHashIsChangedWithBothHashesUpperCase()
    {
        var entry = new BaselineEntry("epic_Data/Managed/Assembly-CSharp.dll", 10, HashA.ToLowerInvariant());

        FileDifference? difference = FileCheckRules.Compare(entry, HashB.ToLowerInvariant(), 12, true, FileOwner.Patch);

        Assert.Equal(new FileDifference(entry.Path, FileDifferenceKind.Changed, FileOwner.Patch, HashA, HashB, 10, 12), difference);
    }

    [Fact]
    public void NoActualHashIsMissing()
    {
        var entry = new BaselineEntry("epic_Data/level0", 10, HashA);

        FileDifference? difference = FileCheckRules.Compare(entry, null, null, false, FileOwner.Unowned);

        Assert.Equal(new FileDifference(entry.Path, FileDifferenceKind.Missing, FileOwner.Unowned, HashA, null, 10, null), difference);
    }

    // A file that is there but gave no hash (locked, denied) is "unreadable", never "missing".
    [Fact]
    public void APresentFileWithoutAHashIsUnreadable()
    {
        var entry = new BaselineEntry("epic_Data/a.bin", 10, HashA);

        FileDifference? difference = FileCheckRules.Compare(entry, null, 10, true, FileOwner.Unowned);

        Assert.Equal(new FileDifference(entry.Path, FileDifferenceKind.Unreadable, FileOwner.Unowned, HashA, null, 10, 10), difference);
    }

    // The patched game needs EEHOffline.dll: a changed one is the patch's own change, a missing or unreadable one is unexpected.
    [Fact]
    public void AMissingOrUnreadablePatchFileIsUnexpected()
    {
        FileDifference changed = new("epic_Data/Managed/Assembly-CSharp.dll", FileDifferenceKind.Changed, FileOwner.Patch, HashA, HashB, 1, 1);
        FileDifference missing = new("epic_Data/Managed/EEHOffline.dll", FileDifferenceKind.Missing, FileOwner.Patch, HashA, null, 1, null);
        FileDifference unreadable = missing with { Kind = FileDifferenceKind.Unreadable, ActualSize = 1 };

        FileCheckResult result = FileCheckRules.Summarize("b", 156, [changed, missing, unreadable], NoMods);

        Assert.Equal([changed], result.Expected);
        Assert.Equal([missing, unreadable], result.Unexpected);
    }

    [Fact]
    public void SummarizeSplitsByOwnerAndKeepsOrder()
    {
        FileDifference[] differences =
        [
            new("epic_Data/Managed/Assembly-CSharp.dll", FileDifferenceKind.Changed, FileOwner.Patch, HashA, HashB, 1, 1),
            new("epic_Data/level1", FileDifferenceKind.Missing, FileOwner.Unowned, HashA, null, 1, null),
            new("epic_Data/output_log.txt", FileDifferenceKind.Changed, FileOwner.GameLog, HashA, HashB, 1, 2),
            new("epic_Data/sharedassets2.assets", FileDifferenceKind.Changed, FileOwner.Mod, HashA, HashB, 1, 1),
            new("epic.exe", FileDifferenceKind.Changed, FileOwner.Unowned, HashA, HashB, 1, 1),
        ];

        FileCheckResult result = FileCheckRules.Summarize("baseline_20261205_174743", 156, differences, new Dictionary<string, string?> { ["epic_Data/sharedassets2.assets"] = HashB });

        Assert.Equal("baseline_20261205_174743", result.Baseline);
        Assert.Equal(156, result.Checked);
        Assert.Equal(151, result.Unchanged);
        Assert.Equal([differences[0], differences[3]], result.Expected);
        Assert.Equal([differences[2]], result.Volatile);
        Assert.Equal([differences[1], differences[4]], result.Unexpected);
    }

    // Phase 6: a changed mod file is expected only with the bytes deployed.json records; other bytes were changed outside the launcher.
    [Fact]
    public void AModFileWithOtherBytesThanTheRecordIsUnexpected()
    {
        FileDifference modded = new("epic_Data/sharedassets2.assets", FileDifferenceKind.Changed, FileOwner.Mod, HashA, HashB, 1, 1);
        var deployed = new Dictionary<string, string?> { ["EPIC_DATA/sharedassets2.assets"] = HashA };

        FileCheckResult result = FileCheckRules.Summarize("b", 2, [modded], deployed);

        Assert.Empty(result.Expected);
        Assert.Equal([modded], result.Unexpected);
    }

    [Theory]
    [InlineData("A", true, ModFileCheckState.Ok)]
    [InlineData("B", true, ModFileCheckState.Damaged)]
    [InlineData(null, true, ModFileCheckState.Damaged)]
    [InlineData(null, false, ModFileCheckState.Missing)]
    public void ADeployedFileIsOkDamagedOrMissing(string? actual, bool present, ModFileCheckState state)
    {
        string? hash = actual is null ? null : actual == "A" ? HashA : HashB;

        ModFileCheck check = FileCheckRules.ModCheckOf("epic_Data/level1", new DeployedOwner("local.demo", "1.0.0"), HashA.ToLowerInvariant(), hash, present);

        Assert.Equal(state, check.State);
        Assert.Equal(HashA, check.ExpectedSha256);
    }

    [Fact]
    public void TheNewestBaselineIgnoresOtherFolders()
    {
        string[] names = ["live_20261205_193835", "baseline_20261205_174743", "baseline_20261204_090000", "baseline_old", "baseline_20261206_000000.bak"];

        Assert.Equal("baseline_20261205_174743", FileCheckRules.NewestBaseline(names, Now));
        Assert.Null(FileCheckRules.NewestBaseline(["live_20261205_193835"], Now));
    }

    // A name dated after now (a typo or a planted folder) would otherwise win "newest" forever; one day of slack covers time zones.
    [Fact]
    public void ABaselineDatedInTheFutureIsIgnored()
    {
        Assert.Equal("baseline_20261205_174743", FileCheckRules.NewestBaseline(["baseline_20261205_174743", "baseline_20990101_000000"], Now));
        Assert.Equal("baseline_20261207_000000", FileCheckRules.NewestBaseline(["baseline_20261205_174743", "baseline_20261207_000000"], Now));
        Assert.Null(FileCheckRules.NewestBaseline(["baseline_20990101_000000", "baseline_20261399_000000"], Now));
    }

    [Theory]
    [InlineData("epic.exe", true)]
    [InlineData("epic_Data/StreamingAssets/Live Tiles_300_v1.png", true)]
    [InlineData("epic_Data/Resources/unity default resources", true)]
    [InlineData("../outside.txt", false)]
    [InlineData("epic_Data/../../outside.txt", false)]
    [InlineData("/epic.exe", false)]
    [InlineData(@"C:\Windows\win.ini", false)]
    [InlineData("re-agent.yaml", false)]
    [InlineData("sub/RE-AGENT.YAML", false)]
    [InlineData("epic_Data//level0", false)]
    [InlineData("", false)]
    public void OnlySafeGameRelativePathsAreRead(string path, bool safe)
    {
        Assert.Equal(safe, FileCheckRules.IsSafeGamePath(path));
    }

    [Fact]
    public void AManifestWithAnUnusableRowHasAProblem()
    {
        Assert.Null(FileCheckRules.BaselineProblem([new BaselineEntry("epic.exe", 1, HashA)]));
        Assert.NotNull(FileCheckRules.BaselineProblem([]));
        Assert.NotNull(FileCheckRules.BaselineProblem([new BaselineEntry("re-agent.yaml", 1, HashA)]));
        Assert.NotNull(FileCheckRules.BaselineProblem([new BaselineEntry("epic.exe", 1, "not a hash")]));
        Assert.NotNull(FileCheckRules.BaselineProblem([new BaselineEntry("epic.exe", 1, null!)]));
    }

    // A JSON null row is a problem named by its row number, not a crash later.
    [Fact]
    public void ANullRowIsAProblemWithItsNumber()
    {
        Assert.Equal("The baseline manifest has an unusable row 2: (empty).",
            FileCheckRules.BaselineProblem([new BaselineEntry("epic.exe", 1, HashA), null]));
    }
}
