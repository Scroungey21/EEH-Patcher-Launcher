// FILE: launcher/Tests/Rules/SaveBackupRulesTests.cs
// WHAT: Tests the save backup rules: new ids numbered above every id of their second (so a backup made after pruning still sorts newest), how many are kept, which ones pruning removes (never a protected one), a backup folder that no longer matches its backup.json (missing, wrong id, changed, extra file), the "<profile id>/<id>" name of a deleted profile's backup (paths refused), newest-first order (_10 after _9) and the list rows.
// ROLE: Tests
// TALKS TO: launcher/Core/Rules/SaveBackupRules.cs, launcher/Core/Rules/SaveRules.cs, launcher/Core/Shapes/SaveBackupEntry.cs, launcher/Core/Shapes/SaveBackupManifest.cs, launcher/Core/Shapes/SaveBackupReason.cs, launcher/Core/Shapes/SaveFile.cs, launcher/Core/Shapes/SaveSource.cs, launcher/Core/Shapes/SaveLocation.cs, launcher/Core/Shapes/SaveOperation.cs, launcher/Core/Shapes/SessionKind.cs, launcher/Core/Shapes/SessionSentinel.cs

using EEH.Core.Rules;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public class SaveBackupRulesTests
{
    private const string Id = "20261206_213005";
    private const string ProfileId = "profile-20261206-213005";
    private static readonly SaveFile Registry = new("save_registry.reg", 10, "AA");
    private static readonly SaveFile Database = new("persistent/eeh_local.db", 20, "BB");

    private static SaveBackupManifest Manifest(string id, params SaveFile[] files) =>
        new(id, ProfileId, "Main", DateTimeOffset.UtcNow, SaveBackupReason.Manual, @"HKCU\Software\EEHRestorationTest\x", SaveRules.FirstLaunch, files);

    [Fact]
    public void ThirtyAreKeptUnlessTheSettingSaysOtherwise()
    {
        Assert.Equal(30, SaveBackupRules.KeepCount(null));
        Assert.Equal(5, SaveBackupRules.KeepCount(5));
        Assert.Equal(int.MaxValue, SaveBackupRules.KeepCount(0));
        Assert.Equal(int.MaxValue, SaveBackupRules.KeepCount(-1));
    }

    [Fact]
    public void PruningRemovesTheOldestButNeverAProtectedOne()
    {
        string[] newestFirst = ["20261206_100004", "20261206_100003", "20261206_100002", "20261206_100001"];
        Assert.Equal(["20261206_100002", "20261206_100001"], SaveBackupRules.ToPrune(newestFirst, 2, []));
        Assert.Equal(["20261206_100002"], SaveBackupRules.ToPrune(newestFirst, 2, ["20261206_100001"]));
        Assert.Empty(SaveBackupRules.ToPrune(newestFirst, 0, []));
        Assert.Empty(SaveBackupRules.ToPrune(newestFirst, null, []));
    }

    [Fact]
    public void AMatchingFolderHasNoProblem()
    {
        Assert.Null(SaveBackupRules.ManifestProblem(Manifest(Id, Registry, Database), Id, [Database, Registry with { Sha256 = "aa" }]));
    }

    [Fact]
    public void AFolderThatNoLongerMatchesItsRecordIsDamaged()
    {
        Assert.Contains("missing or cannot be read", SaveBackupRules.ManifestProblem(null, Id, [Registry]));
        Assert.Contains("names 20261206_000000", SaveBackupRules.ManifestProblem(Manifest("20261206_000000", Registry), Id, [Registry]));
        Assert.Contains("is missing", SaveBackupRules.ManifestProblem(Manifest(Id, Registry, Database), Id, [Registry]));
        Assert.Contains("no longer has the hash", SaveBackupRules.ManifestProblem(Manifest(Id, Registry), Id, [Registry with { Sha256 = "CC" }]));
        Assert.Contains("no longer has the hash", SaveBackupRules.ManifestProblem(Manifest(Id, Registry), Id, [Registry with { Size = 11 }]));
        Assert.Contains("was not part of the backup", SaveBackupRules.ManifestProblem(Manifest(Id, Registry), Id, [Registry, Database]));
    }

    [Fact]
    public void WithoutDropsTopLevelNamesOnly()
    {
        SaveFile manifest = new("backup.json", 1, "00");
        SaveFile nested = new("persistent/backup.json", 1, "00");
        Assert.Equal([Registry, nested], SaveBackupRules.Without([Registry, manifest, nested], "backup.json", "profile.json"));
    }

    [Theory]
    [InlineData(ProfileId + "/" + Id, true)]
    [InlineData(ProfileId + "/" + Id + "_2", true)]
    [InlineData(ProfileId + @"\" + Id, false)]
    [InlineData(ProfileId + "/../" + Id, false)]
    [InlineData("../" + Id, false)]
    [InlineData(ProfileId, false)]
    [InlineData(null, false)]
    public void ADeletedBackupNameIsAProfileIdAndABackupId(string? text, bool valid)
    {
        Assert.Equal(valid, SaveBackupRules.ParseDeletedBackup(text) is not null);
    }

    [Fact]
    public void ADeletedBackupNameRoundTrips()
    {
        Assert.Equal((ProfileId, Id), SaveBackupRules.ParseDeletedBackup(SaveBackupRules.DeletedBackupName(ProfileId, Id)));
    }

    [Fact]
    public void ANewIdIsNumberedAboveEveryIdOfItsSecond()
    {
        DateTime now = new(2026, 12, 6, 21, 30, 5);
        Assert.Equal(Id, SaveBackupRules.NewId([], now));
        Assert.Equal(Id + "_2", SaveBackupRules.NewId([Id], now));
        Assert.Equal(Id + "_4", SaveBackupRules.NewId([Id + "_3", Id + "_2"], now));
        Assert.Equal(Id + "_11", SaveBackupRules.NewId([Id + "_10", "20261206_213004_50", "x"], now));
        Assert.Equal(Id, SaveBackupRules.NewId(["20261206_213004", "20261206_213006"], now));
        string afterPruning = SaveBackupRules.NewId([Id + "_3", Id + "_2"], now);
        Assert.Equal(afterPruning, SaveBackupRules.NewestFirst([Id + "_2", afterPruning, Id + "_3"])[0]);
    }

    [Fact]
    public void NewestFirstOrdersByTimeThenNumber()
    {
        string[] ids = ["20261206_100000", "20261206_100000_10", "20261206_100000_9", "20261207_000000", "not-an-id"];
        Assert.Equal(["20261207_000000", "20261206_100000_10", "20261206_100000_9", "20261206_100000"], SaveBackupRules.NewestFirst(ids));
    }

    [Fact]
    public void AnEntryCarriesTheRecordAndWhetherItIsIntact()
    {
        SaveBackupEntry intact = SaveBackupRules.EntryOf(Id, ProfileId, @"C:\b\" + Id, Manifest(Id, Registry), [Registry]);
        Assert.True(intact.Intact);
        Assert.Equal(SaveBackupReason.Manual, intact.Reason);
        Assert.Equal(new DateTime(2026, 12, 6, 21, 30, 5), intact.Created);
        SaveBackupEntry damaged = SaveBackupRules.EntryOf(Id, ProfileId, @"C:\b\" + Id, null, [Registry]);
        Assert.False(damaged.Intact);
        Assert.NotNull(damaged.Problem);
        Assert.Equal(ProfileId + "/" + Id, SaveBackupRules.DeletedEntryOf(ProfileId, Id, @"C:\d", Manifest(Id, Registry), [Registry]).Backup);
    }

    [Fact]
    public void ABackupFromAnotherSaveLocationIsNotIntactHere()
    {
        var here = new SaveLocation(@"HKCU\Software\EEHRestorationTest\x", @"C:\scratch\x", true, true);
        SaveBackupManifest manifest = Manifest(Id, Registry);
        Assert.Null(SaveBackupRules.ManifestProblem(manifest, Id, [Registry], here));
        Assert.Null(SaveBackupRules.ManifestProblem(manifest with { SaveKey = @"HKEY_CURRENT_USER\Software\EEHRestorationTest\X", SaveFolder = @"c:/scratch/x/" }, Id, [Registry], here));
        Assert.Contains("taken from the save key", SaveBackupRules.ManifestProblem(manifest with { SaveKey = @"HKCU\Software\EEHRestorationTest\y" }, Id, [Registry], here));
        Assert.Contains("taken from the save folder", SaveBackupRules.ManifestProblem(manifest with { SaveFolder = @"C:\scratch\y" }, Id, [Registry], here));
        Assert.False(SaveBackupRules.EntryOf(Id, ProfileId, @"C:\b", manifest with { SaveFolder = @"C:\scratch\y" }, [Registry], here).Intact);
    }

    [Fact]
    public void PruningKeepsTheSentinelsBackupAndTheCopySourceFollowsTheProfile()
    {
        var sentinel = new SessionSentinel(SessionKind.Operation, SaveOperation.SaveRestore, ProfileId, null, "20261206_100000", null, SaveRules.WritingSave, DateTimeOffset.UtcNow, 1);
        Assert.Equal(["a", "20261206_100000"], SaveBackupRules.ProtectedIds(ProfileId, ["a"], sentinel));
        Assert.Equal(["a"], SaveBackupRules.ProtectedIds("profile-20261206-000000", ["a"], sentinel));
        Assert.Equal(SaveSource.Live, SaveBackupRules.CopySourceOf(true, true));
        Assert.Equal(SaveSource.Folder, SaveBackupRules.CopySourceOf(false, true));
        Assert.Equal(SaveSource.FirstLaunch, SaveBackupRules.CopySourceOf(false, false));
    }}
