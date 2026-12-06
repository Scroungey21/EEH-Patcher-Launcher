// FILE: launcher/Tests/Rules/BackupRulesTests.cs
// WHAT: Tests the backup rules: new ids and their _n suffix, the launcher and deploy id forms (path-like text refused), newest-first order (_10 after _9), finding a backup by id only, same-folder comparison, a backup that no longer matches its record, and which files a write changes.
// ROLE: Tests
// TALKS TO: launcher/Core/Rules/BackupRules.cs, launcher/Core/Shapes/BackupEntry.cs, launcher/Core/Shapes/BackupFile.cs, launcher/Core/Shapes/BackupKind.cs, launcher/Core/Shapes/BackupManifest.cs, launcher/Core/Shapes/FileChange.cs, launcher/Core/Shapes/PatchOperation.cs

using EEH.Core.Rules;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public class BackupRulesTests
{
    private const string Assembly = "Assembly-CSharp.dll";
    private const string Helper = "EEHOffline.dll";
    private const string HashA = "AAAA";
    private const string HashB = "BBBB";
    private static readonly DateTime Now = new(2026, 12, 6, 14, 3, 1);

    private static BackupEntry Entry(string id, BackupKind kind = BackupKind.Launcher) =>
        new(id, kind, BackupRules.CreatedOf(id)!.Value, PatchOperation.Repair, null, "C:\\data\\" + id, [], null);

    private static BackupManifest Manifest(string id, params BackupFile[] files) =>
        new(id, DateTimeOffset.UtcNow, PatchOperation.Repair, null, "C:\\Game", "ORIG", files);

    [Fact]
    public void ANewIdIsTheLocalTimeStamp()
    {
        Assert.Equal("20261206_140301", BackupRules.NewId([], Now));
    }

    [Fact]
    public void ACollisionGetsTheNextFreeNumber()
    {
        Assert.Equal("20261206_140301_2", BackupRules.NewId(["20261206_140301"], Now));
        Assert.Equal("20261206_140301_3", BackupRules.NewId(["20261206_140301", "20261206_140301_2"], Now));
        Assert.Equal("20261206_140301_4", BackupRules.NewId(["20261206_140301_3", "20261206_140301", "20261206_140301_2"], Now));
    }

    [Theory]
    [InlineData("20261206_140301", true, false)]
    [InlineData("20261206_140301_2", true, false)]
    [InlineData("20261206_140301_10", true, false)]
    [InlineData("live_20261205_193835", false, true)]
    [InlineData("20261206_140301_1", false, false)]
    [InlineData("20261206_140301_01", false, false)]
    [InlineData("20261306_140301", false, false)]
    [InlineData("..\\20261206_140301", false, false)]
    [InlineData("20261206_140301/x", false, false)]
    [InlineData("C:\\data\\backups\\game\\20261206_140301", false, false)]
    [InlineData("live_20261205_193835.writing", false, false)]
    [InlineData("", false, false)]
    public void IdFormsAreExact(string id, bool launcher, bool deploy)
    {
        Assert.Equal(launcher, BackupRules.IsLauncherId(id));
        Assert.Equal(deploy, BackupRules.IsDeployId(id));
    }

    [Fact]
    public void CreatedOfReadsBothFormsAndRefusesSeparators()
    {
        Assert.Equal(new DateTime(2026, 12, 6, 14, 3, 1), BackupRules.CreatedOf("20261206_140301_4"));
        Assert.Equal(new DateTime(2026, 12, 5, 19, 38, 35), BackupRules.CreatedOf("live_20261205_193835"));
        Assert.Null(BackupRules.CreatedOf("a/20261206_140301"));
        Assert.Null(BackupRules.CreatedOf(null));
    }

    [Fact]
    public void NewestFirstOrdersByTimeThenByNumberAsANumber()
    {
        var entries = new[]
        {
            Entry("20261206_140301_9"), Entry("live_20261205_193835", BackupKind.Deploy), Entry("20261206_140301_10"),
            Entry("20261206_140301"), Entry("20261207_090000"),
        };

        IReadOnlyList<BackupEntry> ordered = BackupRules.NewestFirst(entries);

        Assert.Equal(["20261207_090000", "20261206_140301_10", "20261206_140301_9", "20261206_140301", "live_20261205_193835"], ordered.Select(entry => entry.Id));
    }

    [Fact]
    public void FindMatchesAnIdExactlyAndNeverAPath()
    {
        var entries = new[] { Entry("20261206_140301"), Entry("live_20261205_193835", BackupKind.Deploy) };

        Assert.Equal("20261206_140301", BackupRules.Find("20261206_140301", entries)!.Id);
        Assert.Equal("live_20261205_193835", BackupRules.Find("live_20261205_193835", entries)!.Id);
        Assert.Null(BackupRules.Find("20261206_140302", entries));
        Assert.Null(BackupRules.Find("C:\\data\\20261206_140301", entries));
        Assert.Null(BackupRules.Find(null, entries));
    }

    [Fact]
    public void SameFolderIgnoresCaseSlashesAndTrailingSeparators()
    {
        Assert.True(BackupRules.SameFolder("C:\\Games\\EEH\\", "c:/games/eeh"));
        Assert.False(BackupRules.SameFolder("C:\\Games\\EEH", "C:\\Games\\EEH2"));
    }

    [Fact]
    public void AMatchingManifestHasNoProblem()
    {
        BackupManifest manifest = Manifest("20261206_140301", new BackupFile(Assembly, true, 4, HashA), new BackupFile(Helper, false, null, null));
        var actual = new[] { new BackupFile(Assembly, true, 4, HashA.ToLowerInvariant()), new BackupFile(Helper, false, null, null) };

        Assert.Null(BackupRules.ManifestProblem(manifest, "20261206_140301", "C:\\Game", "c:\\game\\", actual));
    }

    [Fact]
    public void AManifestProblemNamesTheFirstDifference()
    {
        BackupManifest manifest = Manifest("20261206_140301", new BackupFile(Assembly, true, 4, HashA), new BackupFile(Helper, false, null, null));
        var good = new[] { new BackupFile(Assembly, true, 4, HashA), new BackupFile(Helper, false, null, null) };

        Assert.Contains("names another backup", BackupRules.ManifestProblem(manifest, "20261206_140302", "C:\\Game", "C:\\Game", good));
        Assert.Contains("belongs to another install", BackupRules.ManifestProblem(manifest, "20261206_140301", "C:\\Game", "D:\\Game", good));
        Assert.Contains("Assembly-CSharp.dll in backup 20261206_140301 no longer matches",
            BackupRules.ManifestProblem(manifest, "20261206_140301", "C:\\Game", "C:\\Game", [new BackupFile(Assembly, true, 4, HashB), good[1]]));
        Assert.Contains("EEHOffline.dll in backup",
            BackupRules.ManifestProblem(manifest, "20261206_140301", "C:\\Game", "C:\\Game", [good[0], new BackupFile(Helper, true, 2, HashB)]));
        Assert.Contains("no longer matches", BackupRules.ManifestProblem(manifest, "20261206_140301", "C:\\Game", "C:\\Game", [good[0]]));
        Assert.Contains("lists no files", BackupRules.ManifestProblem(Manifest("20261206_140301"), "20261206_140301", "C:\\Game", "C:\\Game", good));
    }

    [Fact]
    public void FilesToWriteComparesTargetWithLiveInTargetOrder()
    {
        var target = new[] { new BackupFile(Assembly, true, null, HashB), new BackupFile(Helper, false, null, null) };
        var live = new[] { new BackupFile(Helper, true, 2, HashA), new BackupFile(Assembly, true, 4, HashA) };

        IReadOnlyList<FileChange> changes = BackupRules.FilesToWrite(target, live);

        Assert.Equal([new FileChange(Assembly, HashA, HashB), new FileChange(Helper, HashA, null)], changes);
        Assert.All(changes, change => Assert.True(BackupRules.Changes(change)));
    }

    [Fact]
    public void EqualOrBothAbsentFilesDoNotChange()
    {
        Assert.False(BackupRules.Changes(new FileChange(Assembly, HashA, HashA.ToLowerInvariant())));
        Assert.False(BackupRules.Changes(new FileChange(Helper, null, null)));
        Assert.True(BackupRules.Changes(new FileChange(Helper, null, HashA)));
    }
}
