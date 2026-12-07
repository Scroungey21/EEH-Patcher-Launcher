// FILE: launcher/Tests/Rules/AndroidArchiveRulesTests.cs
// WHAT: Tests the XAPK entry rules: unsafe names (zip-slip, absolute, drive, backslash, control, empty segments) and duplicates (case ignored) refused with one sentence, too many entries, a manifest.json over 1 MiB, an entry over 4 GiB or expanding more than 200 times; only root APKs and listed expansions extracted; listed files the archive lacks named, and a listed split below the top named as such.
// ROLE: Tests
// TALKS TO: launcher/Core/Rules/AndroidArchiveRules.cs, launcher/Core/Shapes/ArchiveEntry.cs, launcher/Core/Shapes/XapkManifest.cs, launcher/Core/Shapes/XapkExpansion.cs, launcher/Core/Shapes/XapkSplit.cs

using EEH.Core.Rules;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public class AndroidArchiveRulesTests
{
    private const string Obb = "Android/obb/com.gamevil.elements/main.167.com.gamevil.elements.obb";

    private static ArchiveEntry Entry(string name, long length = 10, long compressed = 10) => new(name, length, compressed);

    private static XapkManifest Manifest(string[] expansions, string[]? splits = null)
    {
        return new XapkManifest(2, "com.gamevil.elements", 167, "1.6.7", expansions.Select(file => new XapkExpansion(file, null, null)).ToList(), (splits ?? []).Select(file => new XapkSplit(file, file)).ToList());
    }

    [Theory]
    [InlineData("../evil.apk", "folder in the path")]
    [InlineData("Android/../../evil.obb", "folder in the path")]
    [InlineData("a//b.obb", "folder in the path")]
    [InlineData("./a.apk", "folder in the path")]
    [InlineData("/etc/passwd", "an absolute path")]
    [InlineData("C:/Windows/evil.dll", "a drive letter")]
    [InlineData("a.apk:stream", "a drive letter")]
    [InlineData("..\\evil.apk", "a backslash")]
    [InlineData("a\u0001.apk", "a control character")]
    [InlineData("", "an empty name")]
    public void UnsafeNamesAreRefused(string name, string reason)
    {
        Assert.Contains(reason, AndroidArchiveRules.EntryNameProblem(name));
        string sentence = AndroidArchiveRules.ArchiveProblem("x.xapk", [Entry("manifest.json"), Entry(name)])!;
        Assert.StartsWith("x.xapk holds an entry the launcher will not extract", sentence);
        Assert.EndsWith("Nothing was imported.", sentence);
    }

    [Fact]
    public void SafeNamesFolderEntriesAndCountsAreChecked()
    {
        Assert.Null(AndroidArchiveRules.EntryNameProblem("Android/obb/com.gamevil.elements/"));
        Assert.Null(AndroidArchiveRules.ArchiveProblem("x.xapk", [Entry("manifest.json"), Entry(Obb), Entry("base.apk")]));
        Assert.Contains("the name appears twice", AndroidArchiveRules.ArchiveProblem("x.xapk", [Entry("Base.apk"), Entry("base.APK")]));
        var many = Enumerable.Range(0, AndroidArchiveRules.MaximumEntries + 1).Select(index => Entry($"f{index}")).ToList();
        Assert.Contains("10001 entries", AndroidArchiveRules.ArchiveProblem("x.xapk", many));
    }

    [Fact]
    public void SizesAreCheckedForExtractedEntriesOnly()
    {
        long big = AndroidArchiveRules.MaximumEntryBytes + 1;
        Assert.Contains("larger than 4 GiB", AndroidArchiveRules.ExtractionProblem("x.xapk", [Entry("a.apk", big, big)], ["a.apk"]));
        Assert.Null(AndroidArchiveRules.ExtractionProblem("x.xapk", [Entry("ignored.bin", big, big)], ["a.apk"]));
        Assert.Contains("expand more than 200 times", AndroidArchiveRules.ExtractionProblem("x.xapk", [Entry("a.apk", 4L * 1024 * 1024, 4080)], ["a.apk"]));
        Assert.Null(AndroidArchiveRules.ExtractionProblem("x.xapk", [Entry("a.apk", 1024 * 1024, 10)], ["a.apk"]));
        Assert.Null(AndroidArchiveRules.ExtractionProblem("x.xapk", [Entry("a.apk", 4L * 1024 * 1024, 30_000)], ["a.apk"]));
        Assert.Contains("larger than 1 MiB", AndroidArchiveRules.ExtractionProblem("x.xapk", [Entry("manifest.json", 2 * 1024 * 1024, 100)], []));
    }

    [Fact]
    public void OnlyRootApksAndListedExpansionsAreExtracted()
    {
        IReadOnlyList<ArchiveEntry> entries = [Entry("manifest.json"), Entry("icon.png"), Entry("com.gamevil.elements.apk"), Entry("config.xx.APK"), Entry("lib/x.apk"), Entry(Obb), Entry("Android/obb/com.gamevil.elements/patch.1.com.gamevil.elements.obb"), Entry(".apk")];
        Assert.Equal(["com.gamevil.elements.apk", "config.xx.APK", Obb], AndroidArchiveRules.EntriesToExtract(entries, Manifest([Obb])));
        Assert.Empty(AndroidArchiveRules.MissingEntries(entries, Manifest([Obb], ["config.xx.APK"])));
        Assert.Equal(["Android/obb/x.obb", "gone.apk"], AndroidArchiveRules.MissingEntries(entries, Manifest(["Android/obb/x.obb"], ["lib/x.apk", "gone.apk"])));
    }

    // Finding 33: a listed split the archive holds below the top is named as such, not as missing; an absent one is still missing.
    [Fact]
    public void ANestedSplitIsNamedAsNotAtTheTop()
    {
        IReadOnlyList<ArchiveEntry> entries = [Entry("manifest.json"), Entry("base.apk"), Entry("sub/config.x.apk"), Entry(Obb)];
        Assert.Equal(["sub/config.x.apk"], AndroidArchiveRules.NestedSplits(entries, Manifest([Obb], ["sub/config.x.apk"])));
        Assert.Empty(AndroidArchiveRules.MissingEntries(entries, Manifest([Obb], ["sub/config.x.apk"])));
        Assert.Equal("splitdir.xapk's manifest.json lists the split APK sub/config.x.apk, which is not at the top of the archive (the launcher reads APKs only there). Nothing was imported.", AndroidArchiveRules.ListedProblem("splitdir.xapk", entries, Manifest([Obb], ["sub/config.x.apk"])));
        Assert.Equal("splitdir.xapk's manifest.json lists gone.apk, which the archive does not hold. Nothing was imported.", AndroidArchiveRules.ListedProblem("splitdir.xapk", entries, Manifest([Obb], ["gone.apk"])));
        Assert.Null(AndroidArchiveRules.ListedProblem("splitdir.xapk", entries, Manifest([Obb])));
    }
}
