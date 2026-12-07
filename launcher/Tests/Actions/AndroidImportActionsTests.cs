// FILE: launcher/Tests/Actions/AndroidImportActionsTests.cs
// WHAT: Tests android-import from files on made-up builds in the test data folder: an XAPK stored with build.json and its progress, the same build from separate files, a folder and an APK file unchanged, a different file refused (ANDROID_VERSION_EXISTS) then replaced, an added OBB completing the build, unsafe or damaged archives refused, a cancel, a full disk and a held lock leaving nothing behind, missing sources, another package, extras left out of a folder; a damaged store repaired, fewer identical files unchanged, a different size refused before the copy, the chosen APK read whatever its name, a locked source named as open elsewhere; and android-list (sweeping a killed import's folder) and android-remove. Sources are never changed.
// ROLE: Tests
// TALKS TO: launcher/Core/Actions/AndroidActions.cs, launcher/Core/Connections/AndroidFolderConnection.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/AndroidImportArguments.cs, launcher/Core/Shapes/AndroidImportResult.cs, launcher/Core/Shapes/AndroidBuildEntry.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Tests/Actions/AndroidBuildFixture.cs, launcher/Tests/Actions/AndroidCollection.cs, launcher/Core/Shapes/AndroidFileRole.cs, launcher/Core/Shapes/AndroidImportOutcome.cs, launcher/Core/Shapes/AndroidSourceKind.cs, launcher/Core/Shapes/AndroidVersionArguments.cs, launcher/Core/Shapes/AndroidWarning.cs, launcher/Core/Shapes/AndroidWarningKind.cs, launcher/Tests/TestDataFolder.cs, launcher/Tests/ProgressRecorder.cs, launcher/Core/Connections/AndroidSourceConnection.cs

using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using EEH.Core.Actions;
using EEH.Core.Connections;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

[Collection(AndroidCollection.Name)]
public sealed class AndroidImportActionsTests : IDisposable
{
    private readonly AndroidBuildFixture builds = new();

    public AndroidImportActionsTests()
    {
        AndroidBuildFixture.CleanAndroidFolder();
    }

    public void Dispose()
    {
        AndroidBuildFixture.CleanAndroidFolder();
        builds.Dispose();
    }

    private static string Obb => "Android/obb/" + AndroidBuildFixture.Package + "/" + AndroidBuildFixture.MainObbName();

    private static ActionResult Import(AndroidImportArguments arguments, ProgressRecorder? lines = null, CancellationToken? cancellation = null, Func<long?>? freeBytes = null)
    {
        return AndroidActions.Import(arguments, lines ?? new ProgressRecorder(), cancellation ?? TestContext.Current.CancellationToken, freeBytes);
    }

    private static AndroidImportResult Imported(ActionResult result)
    {
        Assert.True(result.Ok, result.Error?.Code + " " + result.Error?.Message);
        return (AndroidImportResult)result.Data![AndroidActions.ImportKey]!;
    }

    private static string Error(ActionResult result, ErrorCode code)
    {
        Assert.False(result.Ok);
        Assert.Equal(code, result.Error!.Code);
        Assert.EndsWith(".", result.Error.Message);
        return result.Error.Message;
    }

    // Nothing but finished builds (and apk.json) in android\: no import folder, no set-aside build, no lock.
    private static void AssertNoLeftovers()
    {
        string folder = AndroidFolderConnection.Folder;
        string[] names = Directory.Exists(folder) ? Directory.GetFileSystemEntries(folder).Select(path => Path.GetFileName(path)!).ToArray() : [];
        Assert.All(names, name => Assert.True(name.All(char.IsAsciiDigit) || name == "apk.json", name));
    }

    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    private static string[] StoredNames(int code = AndroidBuildFixture.Code)
    {
        return Directory.GetFiles(AndroidFolderConnection.BuildFolder(code)).Select(path => Path.GetFileName(path)!).Order(StringComparer.Ordinal).ToArray();
    }

    [Fact]
    public void AnXapkIsStoredWithItsBuildJson()
    {
        string xapk = builds.StandardXapk(split: "arm64_v8a");
        string before = Hash(xapk);
        var lines = new ProgressRecorder();
        AndroidImportResult result = Imported(Import(new AndroidImportArguments(AndroidSourceKind.Xapk, xapk), lines));
        Assert.Equal((AndroidImportOutcome.Imported, AndroidFolderConnection.BuildFolder(167)), (result.Outcome, result.Folder));
        Assert.Equal(["base.apk", "split_config.arm64_v8a.apk", "main.167.com.gamevil.elements.obb"], result.Build.Files.Select(file => file.Name));
        Assert.Equal([AndroidFileRole.Base, AndroidFileRole.Split, AndroidFileRole.MainObb], result.Build.Files.Select(file => file.Role));
        Assert.Equal(["base.apk", "build.json", "main.167.com.gamevil.elements.obb", "split_config.arm64_v8a.apk"], StoredNames());
        Assert.Equal(Convert.ToHexString(SHA256.HashData(AndroidBuildFixture.Filler(50_000, 7))), result.Build.Files[2].Sha256);
        Assert.All(result.Build.Files, file => Assert.Equal(file.Sha256, Hash(Path.Combine(result.Folder, file.Name))));
        Assert.Equal((AndroidSourceKind.Xapk, "Elements.xapk", "1.6.7"), (result.Build.Source.Kind, result.Build.Source.Description, result.Build.VersionName));
        Assert.Empty(result.Build.Warnings);
        Assert.Equal(before, Hash(xapk));
        AssertNoLeftovers();
        string[] steps = lines.All.Select(line => line.Step).Distinct().ToArray();
        Assert.Equal(["reading", "copying", "checking", "storing"], steps);
        ProgressLine lastCopy = lines.All.Last(line => line.Step == "copying");
        Assert.Equal(lastCopy.Total, lastCopy.Done);
        Assert.Contains("\"versionCode\": 167", File.ReadAllText(Path.Combine(result.Folder, "build.json")));
    }

    [Fact]
    public void TheSameBuildFromAnySourceIsUnchanged()
    {
        AndroidImportResult first = Imported(Import(new AndroidImportArguments(AndroidSourceKind.Xapk, builds.StandardXapk())));
        DateTime written = File.GetLastWriteTimeUtc(Path.Combine(first.Folder, "build.json"));
        string apk = builds.Write("Elements.apk", AndroidBuildFixture.ApkBytes(), "dump");
        string obb = builds.Obb(AndroidBuildFixture.MainObbName(), subfolder: @"dump\Android\obb\com.gamevil.elements");
        AndroidImportResult files = Imported(Import(new AndroidImportArguments(AndroidSourceKind.Files, Files: [obb, apk])));
        AndroidImportResult folder = Imported(Import(new AndroidImportArguments(AndroidSourceKind.Folder, Path.Combine(builds.Folder, "dump"))));
        string beside = builds.Obb(AndroidBuildFixture.MainObbName(), subfolder: "beside");
        AndroidImportResult single = Imported(Import(new AndroidImportArguments(AndroidSourceKind.Apk, builds.Write("e.apk", AndroidBuildFixture.ApkBytes(), "beside"))));
        Assert.Equal([AndroidImportOutcome.Unchanged, AndroidImportOutcome.Unchanged, AndroidImportOutcome.Unchanged], new[] { files.Outcome, folder.Outcome, single.Outcome });
        Assert.All(new[] { files, folder, single }, result => Assert.Equal(first.Build.Files, result.Build.Files));
        Assert.Equal(written, File.GetLastWriteTimeUtc(Path.Combine(first.Folder, "build.json")));
        Assert.True(File.Exists(beside));
        AssertNoLeftovers();
    }

    [Fact]
    public void ADifferentFileIsRefusedUnlessReplaced()
    {
        string apk = builds.Apk("Elements.apk");
        Imported(Import(new AndroidImportArguments(AndroidSourceKind.Files, Files: [apk, builds.Obb(AndroidBuildFixture.MainObbName(), seed: 7)])));
        string other = builds.Obb(AndroidBuildFixture.MainObbName(), seed: 8, subfolder: "other");
        string message = Error(Import(new AndroidImportArguments(AndroidSourceKind.Files, Files: [apk, other])), ErrorCode.AndroidVersionExists);
        Assert.Equal("Version 1.6.7 (version code 167) is already imported with other files (main.167.com.gamevil.elements.obb differs). Replace it? Your source files are not touched.", message);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(AndroidBuildFixture.Filler(50_000, 7))), Hash(Path.Combine(AndroidFolderConnection.BuildFolder(167), AndroidBuildFixture.MainObbName())));
        AssertNoLeftovers();
        AndroidImportResult replaced = Imported(Import(new AndroidImportArguments(AndroidSourceKind.Files, Files: [apk, other], Replace: true)));
        Assert.Equal(AndroidImportOutcome.Replaced, replaced.Outcome);
        Assert.Equal(Hash(other), Hash(Path.Combine(replaced.Folder, AndroidBuildFixture.MainObbName())));
        AssertNoLeftovers();
    }

    [Fact]
    public void AnAddedObbCompletesTheBuild()
    {
        string apk = builds.Apk("Elements.apk");
        AndroidImportResult alone = Imported(Import(new AndroidImportArguments(AndroidSourceKind.Files, Files: [apk])));
        Assert.Equal(AndroidWarningKind.MainObbMissing, Assert.Single(alone.Build.Warnings).Code);
        AndroidImportResult completed = Imported(Import(new AndroidImportArguments(AndroidSourceKind.Files, Files: [apk, builds.Obb(AndroidBuildFixture.MainObbName())])));
        Assert.Equal(AndroidImportOutcome.Completed, completed.Outcome);
        Assert.Equal(["base.apk", "build.json", "main.167.com.gamevil.elements.obb"], StoredNames());
        Assert.Empty(completed.Build.Warnings);
        AssertNoLeftovers();
    }

    [Fact]
    public void UnsafeOrDamagedArchivesAreRefused()
    {
        byte[] manifest = Encoding.UTF8.GetBytes(AndroidBuildFixture.ManifestJson(expansions: [Obb]));
        byte[] apk = AndroidBuildFixture.ApkBytes();
        byte[] obb = AndroidBuildFixture.Filler(50_000, 7);
        string slip = builds.Xapk("slip.xapk", [("manifest.json", manifest), ("com.gamevil.elements.apk", apk), (Obb, obb), ("../evil.apk", apk)]);
        Assert.Contains("../evil.apk: an empty, . or .. folder in the path", Error(Import(new AndroidImportArguments(AndroidSourceKind.Xapk, slip)), ErrorCode.AndroidSourceInvalid));
        Assert.False(File.Exists(Path.Combine(AndroidFolderConnection.Folder, "..", "evil.apk")));
        Assert.False(File.Exists(Path.Combine(TestDataFolder.Folder, "..", "evil.apk")));
        string twice = builds.Xapk("twice.xapk", [("manifest.json", manifest), ("com.gamevil.elements.apk", apk), ("com.gamevil.elements.apk", apk), (Obb, obb)]);
        Assert.Contains("the name appears twice", Error(Import(new AndroidImportArguments(AndroidSourceKind.Xapk, twice)), ErrorCode.AndroidSourceInvalid));
        string missing = builds.Xapk("missing.xapk", [("manifest.json", manifest), ("com.gamevil.elements.apk", apk)]);
        Assert.Contains("lists " + Obb + ", which the archive does not hold", Error(Import(new AndroidImportArguments(AndroidSourceKind.Xapk, missing)), ErrorCode.AndroidSourceInvalid));
        string bomb = builds.Xapk("bomb.xapk", [("manifest.json", manifest), ("com.gamevil.elements.apk", apk), (Obb, new byte[4 * 1024 * 1024])], CompressionLevel.SmallestSize);
        Assert.Contains("it would expand more than 200 times", Error(Import(new AndroidImportArguments(AndroidSourceKind.Xapk, bomb)), ErrorCode.AndroidSourceInvalid));
        byte[] whole = File.ReadAllBytes(builds.StandardXapk("whole.xapk"));
        Assert.Equal("cut.xapk is not a readable APK or XAPK (the archive is damaged or cut short). Nothing was imported.", Error(Import(new AndroidImportArguments(AndroidSourceKind.Xapk, builds.Write("cut.xapk", whole[..(whole.Length / 2)]))), ErrorCode.AndroidSourceInvalid));
        int at = whole.AsSpan().IndexOf(obb.AsSpan(0, 64)) + 500;
        whole[at] ^= 0x5A;
        Assert.Contains("main.167.com.gamevil.elements.obb could not be read: the entry's CRC-32 does not match", Error(Import(new AndroidImportArguments(AndroidSourceKind.Xapk, builds.Write("flipped.xapk", whole))), ErrorCode.AndroidSourceInvalid));
        string noJson = builds.Xapk("nojson.xapk", [("com.gamevil.elements.apk", apk)]);
        Assert.Equal("nojson.xapk: the archive has no entry manifest.json. Nothing was imported.", Error(Import(new AndroidImportArguments(AndroidSourceKind.Xapk, noJson)), ErrorCode.AndroidSourceInvalid));
        Assert.False(Directory.Exists(AndroidFolderConnection.BuildFolder(167)));
        AssertNoLeftovers();
    }

    [Fact]
    public void ACancelAFullDiskAndAHeldLockLeaveNothing()
    {
        string apk = builds.Apk("Elements.apk");
        string obb = builds.Obb(AndroidBuildFixture.MainObbName(), 3 * 1024 * 1024);
        using var cancel = new CancellationTokenSource();
        var lines = new ProgressRecorder(line => { if (line.Step == "copying" && line.Done > 0) { cancel.Cancel(); } });
        Assert.Equal("The import was stopped; nothing was stored.", Error(Import(new AndroidImportArguments(AndroidSourceKind.Files, Files: [apk, obb]), lines, cancel.Token), ErrorCode.Cancelled));
        Assert.False(Directory.Exists(AndroidFolderConnection.BuildFolder(167)));
        AssertNoLeftovers();
        string full = Error(Import(new AndroidImportArguments(AndroidSourceKind.Files, Files: [apk, obb]), freeBytes: () => 1_000_000), ErrorCode.DiskFull);
        Assert.Contains("has 1.0 MB free; the import needs", full);
        AssertNoLeftovers();
        using (IDisposable? held = AndroidFolderConnection.LockImports())
        {
            Error(Import(new AndroidImportArguments(AndroidSourceKind.Files, Files: [apk, obb])), ErrorCode.OperationInProgress);
            Error(AndroidActions.Remove(new AndroidVersionArguments(167)), ErrorCode.OperationInProgress);
        }
        Directory.CreateDirectory(Path.Combine(AndroidFolderConnection.Folder, ".importing-20261207-000000-deadbeef"));
        Assert.Equal(AndroidImportOutcome.Imported, Imported(Import(new AndroidImportArguments(AndroidSourceKind.Files, Files: [apk, obb]))).Outcome);
        AssertNoLeftovers();
    }

    [Fact]
    public void BadSourcesAreRefused()
    {
        string apk = builds.Apk("Elements.apk");
        Error(Import(new AndroidImportArguments(AndroidSourceKind.Apk, Path.Combine(builds.Folder, "gone.apk"))), ErrorCode.NotFound);
        Error(Import(new AndroidImportArguments(AndroidSourceKind.Folder, Path.Combine(builds.Folder, "gone"))), ErrorCode.NotFound);
        Assert.Contains("gone.obb", Error(Import(new AndroidImportArguments(AndroidSourceKind.Files, Files: [apk, Path.Combine(builds.Folder, "gone.obb")])), ErrorCode.NotFound));
        Error(Import(new AndroidImportArguments(AndroidSourceKind.Files, Path: apk, Files: [apk])), ErrorCode.InvalidArgument);
        Assert.Contains("com.other", Error(Import(new AndroidImportArguments(AndroidSourceKind.Apk, builds.Apk("other.apk", package: "com.other", subfolder: "o"))), ErrorCode.AndroidPackageMismatch));
        Assert.Contains("is a split APK", Error(Import(new AndroidImportArguments(AndroidSourceKind.Apk, builds.Apk("s.apk", split: "config.xx", subfolder: "s"))), ErrorCode.AndroidSourceInvalid));
        Assert.Contains("notes.txt is neither an APK nor an OBB", Error(Import(new AndroidImportArguments(AndroidSourceKind.Files, Files: [apk, builds.Write("notes.txt", [1])])), ErrorCode.AndroidSourceInvalid));
        Assert.Contains("broken.apk: ", Error(Import(new AndroidImportArguments(AndroidSourceKind.Files, Files: [builds.Write("broken.apk", [1, 2, 3])])), ErrorCode.AndroidSourceInvalid));
        AssertNoLeftovers();
    }

    [Fact]
    public void AFolderLeavesItsExtrasOut()
    {
        builds.Apk("Elements.apk", subfolder: "dump");
        builds.Obb(AndroidBuildFixture.MainObbName(), subfolder: @"dump\Android\obb\com.gamevil.elements");
        builds.Obb(AndroidBuildFixture.MainObbName(150), subfolder: "dump");
        builds.Write("readme.txt", [1], "dump");
        AndroidImportResult result = Imported(Import(new AndroidImportArguments(AndroidSourceKind.Folder, Path.Combine(builds.Folder, "dump") + "\\")));
        Assert.Equal(["base.apk", "main.167.com.gamevil.elements.obb"], result.Build.Files.Select(file => file.Name));
        AndroidWarning ignored = Assert.Single(result.Build.Warnings);
        Assert.Equal((AndroidWarningKind.FilesIgnored, "Left out: main.150.com.gamevil.elements.obb (not part of this build)."), (ignored.Code, ignored.Message));
        Assert.Equal("dump", result.Build.Source.Description);
    }

    [Fact]
    public void BuildsAreListedAndRemoved()
    {
        Imported(Import(new AndroidImportArguments(AndroidSourceKind.Xapk, builds.StandardXapk())));
        Directory.CreateDirectory(AndroidFolderConnection.BuildFolder(90));
        ActionResult listed = AndroidActions.List();
        var entries = (IReadOnlyList<AndroidBuildEntry>)listed.Data![AndroidActions.BuildsKey]!;
        Assert.Equal(167, Assert.Single(entries).Build.VersionCode);
        Assert.Equal(["90"], (IReadOnlyList<string>)listed.Data[AndroidActions.UnreadableKey]!);
        Error(AndroidActions.Remove(new AndroidVersionArguments(0)), ErrorCode.InvalidArgument);
        Error(AndroidActions.Remove(new AndroidVersionArguments()), ErrorCode.InvalidArgument);
        Assert.Equal(167, AndroidActions.Remove(new AndroidVersionArguments(167)).Data![AndroidActions.RemovedKey]);
        Assert.False(Directory.Exists(AndroidFolderConnection.BuildFolder(167)));
        Assert.Equal("There is no imported Android build with version code 167.", Error(AndroidActions.Remove(new AndroidVersionArguments(167)), ErrorCode.NotFound));
        Assert.Empty((IReadOnlyList<AndroidBuildEntry>)AndroidActions.List().Data![AndroidActions.BuildsKey]!);
    }

    // Finding 25: a stored file deleted or changed (size kept) is put back by importing the same source again, with or without replace.
    [Fact]
    public void ADamagedStoreIsRepairedByTheSameImport()
    {
        string xapk = builds.StandardXapk();
        AndroidImportResult first = Imported(Import(new AndroidImportArguments(AndroidSourceKind.Xapk, xapk)));
        string obb = Path.Combine(first.Folder, AndroidBuildFixture.MainObbName());
        string apk = Path.Combine(first.Folder, "base.apk");
        File.Delete(obb);
        AndroidImportResult repaired = Imported(Import(new AndroidImportArguments(AndroidSourceKind.Xapk, xapk)));
        Assert.Equal(AndroidImportOutcome.Repaired, repaired.Outcome);
        Assert.Equal(first.Build.Files[1].Sha256, Hash(obb));
        byte[] bytes = File.ReadAllBytes(apk);
        bytes[^10] ^= 0x5A;
        File.WriteAllBytes(apk, bytes);
        Assert.Equal(AndroidImportOutcome.Repaired, Imported(Import(new AndroidImportArguments(AndroidSourceKind.Xapk, xapk, Replace: true))).Outcome);
        Assert.Equal(first.Build.Files[0].Sha256, Hash(apk));
        Assert.Equal(AndroidImportOutcome.Unchanged, Imported(Import(new AndroidImportArguments(AndroidSourceKind.Xapk, xapk))).Outcome);
        AssertNoLeftovers();
    }

    // Finding 32: the APK alone after the build was completed with its OBB changes nothing and keeps the OBB.
    [Fact]
    public void FewerIdenticalFilesChangeNothing()
    {
        string apk = builds.Apk("Elements.apk");
        Imported(Import(new AndroidImportArguments(AndroidSourceKind.Files, Files: [apk])));
        Assert.Equal(AndroidImportOutcome.Completed, Imported(Import(new AndroidImportArguments(AndroidSourceKind.Files, Files: [apk, builds.Obb(AndroidBuildFixture.MainObbName())]))).Outcome);
        AndroidImportResult again = Imported(Import(new AndroidImportArguments(AndroidSourceKind.Files, Files: [apk])));
        Assert.Equal(AndroidImportOutcome.Unchanged, again.Outcome);
        Assert.Equal(["base.apk", "main.167.com.gamevil.elements.obb"], again.Build.Files.Select(file => file.Name));
        Assert.Equal(["base.apk", "build.json", "main.167.com.gamevil.elements.obb"], StoredNames());
        AssertNoLeftovers();
    }

    // Finding 20: a file whose size already differs is refused before any byte is copied (files) or before the OBB is extracted (XAPK).
    [Fact]
    public void ADifferentSizeIsRefusedBeforeTheCopy()
    {
        string apk = builds.Apk("Elements.apk");
        Imported(Import(new AndroidImportArguments(AndroidSourceKind.Files, Files: [apk, builds.Obb(AndroidBuildFixture.MainObbName())])));
        string bigger = builds.Obb(AndroidBuildFixture.MainObbName(), 3 * 1024 * 1024, subfolder: "bigger");
        var lines = new ProgressRecorder();
        Assert.Contains("(main.167.com.gamevil.elements.obb differs)", Error(Import(new AndroidImportArguments(AndroidSourceKind.Files, Files: [apk, bigger]), lines), ErrorCode.AndroidVersionExists));
        Assert.DoesNotContain(lines.All, line => line.Step == "copying");
        string xapk = builds.StandardXapk("big.xapk", obbBytes: 3 * 1024 * 1024);
        var archiveLines = new ProgressRecorder();
        Error(Import(new AndroidImportArguments(AndroidSourceKind.Xapk, xapk), archiveLines), ErrorCode.AndroidVersionExists);
        Assert.True(archiveLines.All.Where(line => line.Step == "copying").All(line => line.Done < 1024), string.Join(" ", archiveLines.All.Select(line => line.Step + ":" + line.Done)));
        Assert.Equal(AndroidImportOutcome.Replaced, Imported(Import(new AndroidImportArguments(AndroidSourceKind.Xapk, xapk, Replace: true))).Outcome);
        AssertNoLeftovers();
    }

    // Finding 29: the apk source reads the chosen file as an APK whatever its name; a file that is not an APK is refused with a reason.
    [Fact]
    public void TheChosenApkIsReadWhateverItsName()
    {
        string zip = builds.Write("game.zip", AndroidBuildFixture.ApkBytes(), "zip");
        Assert.Equal(AndroidImportOutcome.Imported, Imported(Import(new AndroidImportArguments(AndroidSourceKind.Apk, zip))).Outcome);
        string xapk = builds.StandardXapk("ok.xapk");
        string message = Error(Import(new AndroidImportArguments(AndroidSourceKind.Apk, xapk)), ErrorCode.AndroidSourceInvalid);
        Assert.Equal("ok.xapk: it has no AndroidManifest.xml. Nothing was imported.", message);
        AssertNoLeftovers();
    }

    // Finding 30: a source another program holds locked is said to be open there, not damaged; a source open for writing with shared reading is read.
    [Fact]
    public void ASourceOpenElsewhereIsNamedSo()
    {
        string xapk = builds.StandardXapk();
        string apk = builds.Apk("Elements.apk", subfolder: "locked");
        using (new FileStream(xapk, FileMode.Open, FileAccess.Read, FileShare.None))
        using (new FileStream(apk, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Equal("Elements.xapk: " + AndroidSourceConnection.InUse + ". Nothing was imported.", Error(Import(new AndroidImportArguments(AndroidSourceKind.Xapk, xapk)), ErrorCode.AndroidSourceInvalid));
            Assert.Equal("Elements.apk: " + AndroidSourceConnection.InUse + ". Nothing was imported.", Error(Import(new AndroidImportArguments(AndroidSourceKind.Apk, apk)), ErrorCode.AndroidSourceInvalid));
        }
        using (new FileStream(xapk, FileMode.Open, FileAccess.ReadWrite, FileShare.Read))
        {
            Assert.Equal(AndroidImportOutcome.Imported, Imported(Import(new AndroidImportArguments(AndroidSourceKind.Xapk, xapk))).Outcome);
        }
        AssertNoLeftovers();
    }

    // Finding 31: an import folder left by a killed import is swept by android-list when no import runs.
    [Fact]
    public void ListingSweepsAKilledImport()
    {
        string left = Path.Combine(AndroidFolderConnection.Folder, ".importing-20261207-000000-deadbeef");
        Directory.CreateDirectory(left);
        File.WriteAllBytes(Path.Combine(left, "incoming-0"), new byte[1000]);
        Assert.True(AndroidActions.List().Ok);
        Assert.False(Directory.Exists(left));
        Directory.CreateDirectory(left);
        using (IDisposable? held = AndroidFolderConnection.LockImports())
        {
            Assert.True(AndroidActions.List().Ok);
            Assert.True(Directory.Exists(left));
        }
        AndroidActions.List();
        AssertNoLeftovers();
    }
}