// FILE: launcher/Tests/Rules/AndroidPairingRulesTests.cs
// WHAT: Tests which files make the build: separate files and the XAPK strictly (unreadable APK, not an APK or OBB, a bad OBB name, no or two bases, another package, a split of another version, a split twice (case ignored), two main OBBs, manifest.json disagreeing), a folder and an APK's folder leniently (best OBB, version mismatch warned, extras named in files_ignored, several bases refused, case-variant splits kept once), an unreadable APK always refused with a reason, the phone (strict APKs, missing main and unreadable OBB folder warned); stored names and order.
// ROLE: Tests
// TALKS TO: launcher/Core/Rules/AndroidPairingRules.cs, launcher/Core/Rules/ExpansionFileRules.cs, launcher/Core/Rules/AndroidWarningRules.cs, launcher/Core/Shapes/AndroidCandidate.cs, launcher/Core/Shapes/AndroidWarning.cs, launcher/Core/Shapes/AndroidManifestFacts.cs, launcher/Core/Shapes/AndroidPairing.cs, launcher/Core/Shapes/AndroidWarningKind.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/XapkManifest.cs

using EEH.Core.Rules;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public class AndroidPairingRulesTests
{
    private const string Game = "com.gamevil.elements";

    private static AndroidCandidate Apk(string name, string package = Game, int code = 167, string? split = null) => new(name, name, 100, new AndroidManifestFacts(package, code, "1.6.7", split));

    private static AndroidCandidate Obb(string name) => new(name, name, 200, Expansion: ExpansionFileRules.Parse(name));

    private static XapkManifest Manifest(string package = Game, int code = 167) => new(2, package, code, "1.6.7", [], []);

    private static string[] Stored(AndroidPairing pairing) => pairing.Files.Select(file => file.StoredName).ToArray();

    private static AndroidWarningKind[] Kinds(AndroidPairing pairing) => pairing.Warnings.Select(warning => warning.Code).ToArray();

    [Fact]
    public void SeparateFilesPairWithCanonicalNames()
    {
        var (pairing, code, _) = AndroidPairingRules.ForFiles([Obb("patch.167.com.gamevil.elements.obb"), Apk("z.apk", split: "config.xx"), Apk("Elements.apk"), Obb("MAIN.167.com.gamevil.elements.OBB")], "The chosen files");
        Assert.Null(code);
        Assert.Equal(["base.apk", "split_config.xx.apk", "main.167.com.gamevil.elements.obb", "patch.167.com.gamevil.elements.obb"], Stored(pairing!));
        Assert.Empty(pairing!.Warnings);
        AndroidWarning missing = Assert.Single(AndroidPairingRules.ForFiles([Apk("a.apk")], "x").Pairing!.Warnings);
        Assert.Equal((AndroidWarningKind.MainObbMissing, "There is no main OBB (main.167.com.gamevil.elements.obb): the game cannot load its data without it."), (missing.Code, missing.Message));
    }

    [Fact]
    public void SeparateFilesAreStrict()
    {
        Assert.Equal(ErrorCode.AndroidSourceInvalid, AndroidPairingRules.ForFiles([new AndroidCandidate("a.apk", "a.apk", 1, Problem: "its AndroidManifest.xml is damaged")], "x").Code);
        Assert.Contains("neither an APK nor an OBB", AndroidPairingRules.ForFiles([Apk("a.apk"), new AndroidCandidate("r.txt", "r.txt", 1)], "x").Problem);
        Assert.Contains("is not named main.", AndroidPairingRules.ForFiles([Apk("a.apk"), Obb("game.obb")], "x").Problem);
        Assert.Contains("holds no base APK", AndroidPairingRules.ForFiles([Apk("s.apk", split: "config.xx")], "The chosen files").Problem);
        Assert.Contains("more than one base APK (a.apk, b.apk)", AndroidPairingRules.ForFiles([Apk("a.apk"), Apk("b.apk")], "x").Problem);
        Assert.Equal(ErrorCode.AndroidPackageMismatch, AndroidPairingRules.ForFiles([Apk("a.apk", package: "com.other")], "x").Code);
        Assert.Equal(ErrorCode.AndroidPackageMismatch, AndroidPairingRules.ForFiles([Apk("a.apk"), Apk("s.apk", package: "com.other", split: "x")], "x").Code);
        Assert.Equal(ErrorCode.AndroidPackageMismatch, AndroidPairingRules.ForFiles([Apk("a.apk"), Obb("main.167.com.other.obb")], "x").Code);
        Assert.Contains("is for version code 168", AndroidPairingRules.ForFiles([Apk("a.apk"), Apk("s.apk", code: 168, split: "x")], "x").Problem);
        Assert.Contains("are both the split x", AndroidPairingRules.ForFiles([Apk("a.apk"), Apk("s.apk", split: "x"), Apk("t.apk", split: "x")], "x").Problem);
        Assert.Contains("cannot store", AndroidPairingRules.ForFiles([Apk("a.apk"), Apk("s.apk", split: "../x")], "x").Problem);
        Assert.Contains("are both a main OBB", AndroidPairingRules.ForFiles([Apk("a.apk"), Obb("main.167.com.gamevil.elements.obb"), Obb("main.166.com.gamevil.elements.obb")], "x").Problem);
    }

    [Fact]
    public void TheArchiveMustAgreeWithItsManifest()
    {
        Assert.Null(AndroidPairingRules.ForArchive([Apk("e.apk")], [Obb("main.167.com.gamevil.elements.obb")], Manifest(), "E.xapk").Code);
        Assert.Contains("manifest.json says version code 168 but its APK says version code 167", AndroidPairingRules.ForArchive([Apk("e.apk")], [], Manifest(code: 168), "E.xapk").Problem);
        Assert.Contains("says package com.x but its APK says package com.gamevil.elements", AndroidPairingRules.ForArchive([Apk("e.apk")], [], Manifest(package: "com.x"), "E.xapk").Problem);
        Assert.Contains("E.xapk holds no base APK", AndroidPairingRules.ForArchive([], [], Manifest(), "E.xapk").Problem);
    }

    [Fact]
    public void AFolderChoosesLeniently()
    {
        AndroidCandidate[] all = [Apk("Elements.apk"), Apk("s.apk", split: "config.xx"), Apk("old.apk", code: 100, split: "config.xx"), Obb("main.160.com.gamevil.elements.obb"), Obb("main.150.com.gamevil.elements.obb"), Obb("patch.167.com.gamevil.elements.obb"), Obb("main.167.com.other.obb"), new AndroidCandidate("x.apk", "x.apk", 1, Problem: "damaged")];
        AndroidPairing pairing = AndroidPairingRules.ForFolder(all, "dump").Pairing!;
        Assert.Equal(["base.apk", "split_config.xx.apk", "main.160.com.gamevil.elements.obb", "patch.167.com.gamevil.elements.obb"], Stored(pairing));
        Assert.Equal([AndroidWarningKind.ObbVersionMismatch, AndroidWarningKind.FilesIgnored], Kinds(pairing));
        Assert.Equal("main.160.com.gamevil.elements.obb is for version code 160, the APK is 167; the game may not find it.", pairing.Warnings[0].Message);
        Assert.Equal("Left out: main.150.com.gamevil.elements.obb, main.167.com.other.obb, old.apk, x.apk (not part of this build).", pairing.Warnings[1].Message);
        Assert.Equal("f00, f01, f02, f03, f04, f05, f06, f07, f08, f09 and 2 more", AndroidWarningRules.NameList(Enumerable.Range(0, 12).Select(index => $"f{index:00}").Reverse()));
        Assert.Contains("more than one base APK", AndroidPairingRules.ForFolder([Apk("a.apk"), Apk("b.apk")], "dump").Problem);
        Assert.Equal(ErrorCode.AndroidPackageMismatch, AndroidPairingRules.ForFolder([Apk("a.apk", package: "com.x")], "dump").Code);
        Assert.Contains("dump holds no base APK", AndroidPairingRules.ForFolder([Obb("main.167.com.gamevil.elements.obb")], "dump").Problem);
    }

    [Fact]
    public void AnApkFileIsTheBase()
    {
        AndroidPairing pairing = AndroidPairingRules.ForApk(Apk("chosen.apk"), [Apk("other.apk"), Obb("main.167.com.gamevil.elements.obb")]).Pairing!;
        Assert.Equal("chosen.apk", pairing.Files[0].Candidate.SourceName);
        Assert.Equal([AndroidWarningKind.FilesIgnored], Kinds(pairing));
        Assert.Contains("is a split APK (config.xx); choose the base APK", AndroidPairingRules.ForApk(Apk("s.apk", split: "config.xx"), []).Problem);
        Assert.Equal(ErrorCode.AndroidPackageMismatch, AndroidPairingRules.ForApk(Apk("a.apk", package: "com.x"), []).Code);
    }

    [Fact]
    public void ThePhoneWarnsAboutItsObbFolder()
    {
        AndroidPairing pairing = AndroidPairingRules.ForPhone([Apk("base.apk"), Apk("split_config.xx.apk", split: "config.xx")], [Obb("main.167.com.gamevil.elements.obb")], null).Pairing!;
        Assert.Equal(["base.apk", "split_config.xx.apk", "main.167.com.gamevil.elements.obb"], Stored(pairing));
        Assert.Empty(pairing.Warnings);
        Assert.Equal([AndroidWarningKind.ObbUnreadable, AndroidWarningKind.MainObbMissing], Kinds(AndroidPairingRules.ForPhone([Apk("base.apk")], [], "Permission denied").Pairing!));
        Assert.Equal(ErrorCode.AndroidSourceInvalid, AndroidPairingRules.ForPhone([Apk("base.apk"), Apk("b2.apk")], [], null).Code);
    }

    // Finding 26: split names that differ only in case would be one stored file on NTFS: refused strictly, the first one kept leniently.
    [Fact]
    public void SplitNamesDifferingInCaseAreOneSplit()
    {
        AndroidCandidate upper = Apk("u.apk", split: "config.A");
        AndroidCandidate lower = Apk("l.apk", split: "config.a");
        Assert.Contains("are both the split config.", AndroidPairingRules.ForFiles([Apk("a.apk"), upper, lower], "x").Problem);
        Assert.Contains("are both the split config.", AndroidPairingRules.ForFiles([Apk("a.apk"), lower, upper], "x").Problem);
        Assert.Contains("are both the split config.", AndroidPairingRules.ForPhone([Apk("base.apk"), upper, lower], [], null).Problem);
        AndroidPairing folder = AndroidPairingRules.ForFolder([Apk("a.apk"), upper, lower], "dump").Pairing!;
        Assert.Equal(["base.apk", "split_config.a.apk"], Stored(folder));
        Assert.Equal("Left out: u.apk (not part of this build).", Assert.Single(folder.Warnings, warning => warning.Code == AndroidWarningKind.FilesIgnored).Message);
    }

    // Finding 29: an APK that could not be read without a recorded reason is still refused with a sentence, never "name: ."
    [Fact]
    public void AnUnreadableApkAlwaysHasAReason()
    {
        var silent = new AndroidCandidate("game.zip", "game.zip", 1);
        Assert.Equal("game.zip: it is not a readable APK. Nothing was imported.", AndroidPairingRules.ForApk(silent, []).Problem);
        Assert.Equal("a.apk: it is not a readable APK. Nothing was imported.", AndroidPairingRules.ForFiles([new AndroidCandidate("a.apk", "a.apk", 1)], "x").Problem);
    }
}