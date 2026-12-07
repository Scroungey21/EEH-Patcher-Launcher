// FILE: launcher/Tests/Rules/AndroidImportRulesTests.cs
// WHAT: Tests the import decisions: the argument refusals per source (an undefined source number included), build.json built in stored order with upper-case hashes, the outcome against a stored build (imported, unchanged, completed, replaced, ANDROID_VERSION_EXISTS naming the first difference, an unreadable stored build, a damaged store repaired, fewer identical files unchanged), every early refusal (before the copy) also a late refusal, the space needed saturating instead of overflowing, the source description (never a path or serial), path names, the space needed and the progress throttle.
// ROLE: Tests
// TALKS TO: launcher/Core/Rules/AndroidImportRules.cs, launcher/Core/Shapes/AndroidImportArguments.cs, launcher/Core/Shapes/AndroidBuild.cs, launcher/Core/Shapes/AndroidBuildFile.cs, launcher/Core/Shapes/AndroidPairing.cs, launcher/Core/Shapes/AndroidManifestFacts.cs, launcher/Core/Shapes/AndroidSource.cs, launcher/Core/Shapes/AndroidImportOutcome.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/AndroidFileRole.cs, launcher/Core/Shapes/AndroidSourceKind.cs

using EEH.Core.Rules;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public class AndroidImportRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 10, 0, 0, TimeSpan.Zero);

    private static AndroidBuildFile File(AndroidFileRole role, string name, string hash = "ab") => new(role, name, 10, hash);

    private static AndroidBuild Build(string versionName, params AndroidBuildFile[] files)
    {
        var pairing = new AndroidPairing(new AndroidManifestFacts("com.gamevil.elements", 167, versionName, null), [], []);
        return AndroidImportRules.BuildOf(pairing, files, new AndroidSource(AndroidSourceKind.Files, "a.apk"), Now);
    }

    [Theory]
    [InlineData(null, null, null, null, "\"source\"")]
    [InlineData((AndroidSourceKind)99, "a.xapk", null, null, "\"source\"")]
    [InlineData(AndroidSourceKind.Xapk, null, null, null, "Give \"path\": the xapk file to import.")]
    [InlineData(AndroidSourceKind.Folder, " ", null, null, "Give \"path\": the folder to import.")]
    [InlineData(AndroidSourceKind.Apk, "a.apk", null, "S1", "\"serial\" is not used by the apk source.")]
    [InlineData(AndroidSourceKind.Adb, "a.apk", null, null, "\"path\" is not used by the adb source.")]
    [InlineData(AndroidSourceKind.Files, null, null, null, "Give \"files\"")]
    public void ArgumentsAreChecked(AndroidSourceKind? kind, string? path, string? files, string? serial, string expected)
    {
        var arguments = new AndroidImportArguments(kind, path, files is null ? null : [files], serial);
        (ErrorCode Code, string Message)? problem = AndroidImportRules.ArgumentsProblem(arguments);
        Assert.Equal(ErrorCode.InvalidArgument, problem!.Value.Code);
        Assert.Contains(expected, problem.Value.Message);
    }

    [Fact]
    public void FittingArgumentsPass()
    {
        Assert.Null(AndroidImportRules.ArgumentsProblem(new AndroidImportArguments(AndroidSourceKind.Adb, Serial: "S1", Adb: "x.exe", Replace: true)));
        Assert.Null(AndroidImportRules.ArgumentsProblem(new AndroidImportArguments(AndroidSourceKind.Files, Files: ["a.apk", "b.obb"])));
        Assert.NotNull(AndroidImportRules.ArgumentsProblem(new AndroidImportArguments(AndroidSourceKind.Files, Files: ["a.apk", ""])));
        Assert.NotNull(AndroidImportRules.ArgumentsProblem(new AndroidImportArguments(AndroidSourceKind.Folder, Path: "d", Adb: "x.exe")));
    }

    [Fact]
    public void TheBuildIsInStoredOrderWithUpperCaseHashes()
    {
        AndroidBuild build = Build("1.6.7", File(AndroidFileRole.PatchObb, "patch.obb"), File(AndroidFileRole.Split, "split_b.apk"), File(AndroidFileRole.MainObb, "main.obb"), File(AndroidFileRole.Base, "base.apk", "cd"), File(AndroidFileRole.Split, "split_a.apk"));
        Assert.Equal(["base.apk", "split_a.apk", "split_b.apk", "main.obb", "patch.obb"], build.Files.Select(file => file.Name));
        Assert.Equal("CD", build.Files[0].Sha256);
        Assert.Equal(("com.gamevil.elements", 167, "1.6.7", Now), (build.Package, build.VersionCode, build.VersionName, build.ImportedUtc));
    }

    [Fact]
    public void TheOutcomeFollowsTheStoredBuild()
    {
        AndroidBuild stored = Build("1.6.7", File(AndroidFileRole.Base, "base.apk"));
        AndroidBuild same = Build("1.6.7", File(AndroidFileRole.Base, "base.apk", "AB"));
        AndroidBuild more = Build("1.6.7", File(AndroidFileRole.Base, "base.apk"), File(AndroidFileRole.MainObb, "main.obb"));
        AndroidBuild other = Build("1.6.7", File(AndroidFileRole.Base, "base.apk", "ff"));
        Assert.Equal(AndroidImportOutcome.Imported, AndroidImportRules.OutcomeOf(null, false, stored, false, false).Outcome);
        Assert.Equal(AndroidImportOutcome.Unchanged, AndroidImportRules.OutcomeOf(stored, false, same, false, true).Outcome);
        Assert.Equal(AndroidImportOutcome.Completed, AndroidImportRules.OutcomeOf(stored, false, more, false, true).Outcome);
        Assert.Equal(AndroidImportOutcome.Replaced, AndroidImportRules.OutcomeOf(stored, false, other, true, true).Outcome);
        Assert.Null(AndroidImportRules.OutcomeOf(stored, false, other, true, true).Refusal);
        Assert.Equal("Version 1.6.7 (version code 167) is already imported with other files (base.apk differs). Replace it? Your source files are not touched.", AndroidImportRules.OutcomeOf(stored, false, other, false, true).Refusal);
        Assert.Contains("(the version name is 1.6.6)", AndroidImportRules.OutcomeOf(Build("1.6.6", File(AndroidFileRole.Base, "base.apk")), false, stored, false, true).Refusal);
        Assert.Contains("(its build.json cannot be read)", AndroidImportRules.OutcomeOf(null, true, stored, false, false).Refusal);
        Assert.Equal(AndroidImportOutcome.Replaced, AndroidImportRules.OutcomeOf(null, true, stored, true, false).Outcome);
    }

    // Finding 25: the same files over a store whose files are missing or changed are Repaired (with or without replace), never Unchanged.
    [Fact]
    public void ADamagedStoreIsRepaired()
    {
        AndroidBuild stored = Build("1.6.7", File(AndroidFileRole.Base, "base.apk"), File(AndroidFileRole.MainObb, "main.obb"));
        AndroidBuild same = Build("1.6.7", File(AndroidFileRole.Base, "base.apk"), File(AndroidFileRole.MainObb, "main.obb"));
        Assert.Equal((AndroidImportOutcome?)AndroidImportOutcome.Repaired, AndroidImportRules.OutcomeOf(stored, false, same, false, false).Outcome);
        Assert.Equal((AndroidImportOutcome?)AndroidImportOutcome.Repaired, AndroidImportRules.OutcomeOf(stored, false, same, true, false).Outcome);
        Assert.Equal((AndroidImportOutcome?)AndroidImportOutcome.Unchanged, AndroidImportRules.OutcomeOf(stored, false, same, true, true).Outcome);
    }

    // Finding 32: fewer files, none different, over an intact store is Unchanged (nothing asked, the stored OBB kept); over a damaged store it is not.
    [Fact]
    public void TheSameFilesWithFewerAreUnchanged()
    {
        AndroidBuild stored = Build("1.6.7", File(AndroidFileRole.Base, "base.apk"), File(AndroidFileRole.MainObb, "main.obb"));
        AndroidBuild apkOnly = Build("1.6.7", File(AndroidFileRole.Base, "base.apk"));
        AndroidBuild otherApk = Build("1.6.7", File(AndroidFileRole.Base, "base.apk", "ff"));
        Assert.True(AndroidImportRules.IsSubset(stored, apkOnly));
        Assert.False(AndroidImportRules.IsSubset(stored, otherApk));
        Assert.False(AndroidImportRules.IsSubset(stored, stored));
        Assert.Equal((AndroidImportOutcome?)AndroidImportOutcome.Unchanged, AndroidImportRules.OutcomeOf(stored, false, apkOnly, false, true).Outcome);
        Assert.Contains("(main.obb is not in the new files)", AndroidImportRules.OutcomeOf(stored, false, apkOnly, false, false).Refusal);
        Assert.Contains("(base.apk differs)", AndroidImportRules.OutcomeOf(stored, false, otherApk, false, true).Refusal);
    }

    // Finding 20: each row is a stored build and the files planned before any copy (names, roles, sizes; hashes unknown). The early answer must never
    // refuse a build the late answer would accept, whatever the hashes turn out to be: the late answer is asked with the most lenient hashes (all equal
    // to the stored ones) over an intact store.
    public static TheoryData<string, string, string, bool, bool> EarlyRows => new()
    {
        { "base.apk:10", "base.apk:10", "1.6.7", false, false },
        { "base.apk:10", "base.apk:11", "1.6.7", false, true },
        { "base.apk:10", "base.apk:10,main.obb:20", "1.6.7", false, false },
        { "base.apk:10,main.obb:20", "base.apk:10", "1.6.7", false, false },
        { "base.apk:10,main.obb:20", "base.apk:10,main.obb:21", "1.6.7", false, true },
        { "base.apk:10,main.obb:20", "base.apk:10,patch.obb:20", "1.6.7", false, true },
        { "base.apk:10,main.obb:20", "base.apk:10,main.obb:20:patch", "1.6.7", false, true },
        { "base.apk:10,split_a.apk:5", "base.apk:10,split_b.apk:5", "1.6.7", false, true },
        { "base.apk:10", "base.apk:10", "1.6.6", false, true },
        { "", "base.apk:10", "1.6.7", true, true },
        { "", "base.apk:10", "1.6.7", false, false },
    };

    [Theory]
    [MemberData(nameof(EarlyRows))]
    public void AnEarlyRefusalIsAlwaysALateRefusal(string storedFiles, string plannedFiles, string versionName, bool unreadable, bool refusedEarly)
    {
        AndroidBuild? stored = storedFiles.Length == 0 ? null : Build("1.6.7", Files(storedFiles));
        var facts = new AndroidManifestFacts("com.gamevil.elements", 167, versionName, null);
        AndroidBuildFile[] planned = Files(plannedFiles).Select(file => file with { Sha256 = string.Empty }).ToArray();
        string? early = AndroidImportRules.EarlyRefusal(stored, unreadable, facts, planned, replace: false);
        Assert.Equal(refusedEarly, early is not null);
        Assert.Null(AndroidImportRules.EarlyRefusal(stored, unreadable, facts, planned, replace: true));
        AndroidBuild fresh = Build(versionName, Files(plannedFiles));
        (AndroidImportOutcome? outcome, string? late) = AndroidImportRules.OutcomeOf(stored, unreadable, fresh, false, true);
        if (early is not null)
        {
            Assert.Null(outcome);
            Assert.NotNull(late);
            Assert.StartsWith("Version " + versionName + " (version code 167) is already imported with other files (", early);
        }
    }

    // "name:size" or "name:size:patch" (a role other than the name's own), comma separated; every hash "ab".
    private static AndroidBuildFile[] Files(string text) => text.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(item =>
    {
        string[] parts = item.Split(':');
        AndroidFileRole role = parts.Length > 2 ? AndroidFileRole.PatchObb
            : parts[0] == "base.apk" ? AndroidFileRole.Base : parts[0].StartsWith("split_", StringComparison.Ordinal) ? AndroidFileRole.Split
            : parts[0].StartsWith("main.", StringComparison.Ordinal) ? AndroidFileRole.MainObb : AndroidFileRole.PatchObb;
        return new AndroidBuildFile(role, parts[0], long.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture), "ab");
    }).ToArray();
    [Fact]
    public void DescriptionsAndNamesHoldNoPaths()
    {
        Assert.Equal("a.apk, main.obb", AndroidImportRules.DescriptionOf(AndroidSourceKind.Files, [@"C:\Users\me\a.apk", "D:/x/main.obb"], null, null));
        Assert.Equal("dump", AndroidImportRules.DescriptionOf(AndroidSourceKind.Folder, [], @"C:\Users\me\dump\", null));
        Assert.Equal("phone Pixel 7", AndroidImportRules.DescriptionOf(AndroidSourceKind.Adb, [], null, "Pixel_7"));
        Assert.Equal("phone over USB", AndroidImportRules.DescriptionOf(AndroidSourceKind.Adb, [], null, null));
        Assert.Equal("base.apk", AndroidImportRules.NameOf("/data/app/x==/base.apk"));
    }

    [Fact]
    public void SpaceAndProgressAreCounted()
    {
        Assert.Equal(300 + AndroidImportRules.FreeSpaceMargin, AndroidImportRules.NeededBytes([100, 200]));
        // Finding 27: absurd sizes (a phone may report them) saturate instead of overflowing; a negative size counts 0.
        Assert.Equal(long.MaxValue, AndroidImportRules.NeededBytes([5_000_000_000_000_000_000, 5_000_000_000_000_000_000]));
        Assert.Equal(long.MaxValue, AndroidImportRules.NeededBytes([long.MaxValue]));
        Assert.Equal(AndroidImportRules.FreeSpaceMargin, AndroidImportRules.NeededBytes([-5]));
        Assert.False(AndroidImportRules.ShouldReport(0, 999_999, 100_000_000));
        Assert.True(AndroidImportRules.ShouldReport(0, 1_000_000, 100_000_000));
        Assert.True(AndroidImportRules.ShouldReport(0, 8L * 1024 * 1024, 10_000_000_000));
        Assert.False(AndroidImportRules.ShouldReport(0, 8L * 1024 * 1024 - 1, 10_000_000_000));
        Assert.True(AndroidImportRules.ShouldReport(5, 10, 10));
        Assert.Equal((1, int.MaxValue), (AndroidImportRules.Kibibytes(2047), AndroidImportRules.Kibibytes(long.MaxValue)));
        Assert.Equal("186.6 MB", AndroidImportRules.SizeText(186_600_000));
    }
}
