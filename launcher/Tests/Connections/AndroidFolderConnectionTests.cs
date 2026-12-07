// FILE: launcher/Tests/Connections/AndroidFolderConnectionTests.cs
// WHAT: Tests the store in the test data folder's android\: the import lock is exclusive and released, leftovers swept (import folders deleted, a set-aside build put back or deleted), only import folders removed by RemoveImportFolder, build.json written and read (missing, unreadable), a build moved in and replaced, only digit folders listed, and a build folder holding a junction refused by RemoveBuild with the junction's target untouched.
// ROLE: Tests
// TALKS TO: launcher/Core/Connections/AndroidFolderConnection.cs, launcher/Core/Shapes/AndroidBuild.cs, launcher/Core/Shapes/AndroidBuildFile.cs, launcher/Core/Shapes/AndroidSource.cs, launcher/Tests/Actions/AndroidBuildFixture.cs, launcher/Tests/Actions/AndroidCollection.cs, launcher/Core/Shapes/AndroidFileRole.cs, launcher/Core/Shapes/AndroidSourceKind.cs

using System.Diagnostics;
using EEH.Core.Connections;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

[Collection(AndroidCollection.Name)]
public sealed class AndroidFolderConnectionTests : IDisposable
{
    public AndroidFolderConnectionTests()
    {
        AndroidBuildFixture.CleanAndroidFolder();
    }

    public void Dispose()
    {
        AndroidBuildFixture.CleanAndroidFolder();
    }

    private static AndroidBuild Build(int code) => new("com.gamevil.elements", "1.6.7", code, [new AndroidBuildFile(AndroidFileRole.Base, "base.apk", 3, "AB")], [], new AndroidSource(AndroidSourceKind.Apk, "a.apk"), DateTimeOffset.UnixEpoch);

    private static string Filled(int code)
    {
        string folder = AndroidFolderConnection.CreateImportFolder()!;
        File.WriteAllBytes(Path.Combine(folder, "base.apk"), [1, 2, 3]);
        Assert.True(AndroidFolderConnection.WriteBuild(folder, Build(code)));
        return folder;
    }

    private static string[] Names() => Directory.GetFileSystemEntries(AndroidFolderConnection.Folder).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToArray()!;

    [Fact]
    public void TheLockIsExclusiveAndReleased()
    {
        using (IDisposable? held = AndroidFolderConnection.LockImports())
        {
            Assert.NotNull(held);
            Assert.Null(AndroidFolderConnection.LockImports());
        }
        using IDisposable? again = AndroidFolderConnection.LockImports();
        Assert.NotNull(again);
    }

    [Fact]
    public void ABuildIsMovedInReadListedAndReplaced()
    {
        Assert.True(AndroidFolderConnection.MoveIntoPlace(Filled(167), 167));
        AndroidBuild read = AndroidFolderConnection.ReadBuild(AndroidFolderConnection.BuildFolder(167), out bool unreadable)!;
        Assert.Equal((167, "1.6.7", Build(167).Files[0], Build(167).Source), (read.VersionCode, read.VersionName, Assert.Single(read.Files), read.Source));
        Assert.False(unreadable);
        Assert.False(AndroidFolderConnection.MoveIntoPlace(Filled(167), 167));
        string replacement = Filled(167);
        File.WriteAllBytes(Path.Combine(replacement, "main.obb"), [9]);
        Assert.True(AndroidFolderConnection.ReplaceInPlace(replacement, 167));
        Assert.True(File.Exists(Path.Combine(AndroidFolderConnection.BuildFolder(167), "main.obb")));
        Assert.DoesNotContain(Names(), name => name.StartsWith(".replaced-", StringComparison.Ordinal));
        Directory.CreateDirectory(AndroidFolderConnection.BuildFolder(5));
        Directory.CreateDirectory(Path.Combine(AndroidFolderConnection.Folder, "notes"));
        var listed = AndroidFolderConnection.ListBuilds();
        Assert.Equal(["167", "5"], listed.Select(item => item.Name).Order(StringComparer.Ordinal));
        Assert.Null(listed.Single(item => item.Name == "5").Build);
        Assert.Null(AndroidFolderConnection.ReadBuild(AndroidFolderConnection.BuildFolder(5), out bool empty));
        Assert.True(empty);
        File.WriteAllText(Path.Combine(AndroidFolderConnection.BuildFolder(5), "build.json"), "{not json");
        Assert.Null(AndroidFolderConnection.ReadBuild(AndroidFolderConnection.BuildFolder(5), out bool damaged));
        Assert.True(damaged);
        Assert.Null(AndroidFolderConnection.ReadBuild(AndroidFolderConnection.BuildFolder(6), out bool missing));
        Assert.False(missing);
    }

    [Fact]
    public void LeftoversAreSwept()
    {
        string killed = Filled(167);
        Assert.True(AndroidFolderConnection.MoveIntoPlace(Filled(168), 168));
        string orphan = Path.Combine(AndroidFolderConnection.Folder, ".replaced-20261207-000000-aaaaaaaa");
        Directory.Move(AndroidFolderConnection.BuildFolder(168), orphan);
        string stale = Path.Combine(AndroidFolderConnection.Folder, ".replaced-20261207-000000-bbbbbbbb");
        Directory.Move(Filled(168), stale);
        Assert.True(AndroidFolderConnection.MoveIntoPlace(Filled(169), 169));
        Directory.Move(AndroidFolderConnection.BuildFolder(169), Path.Combine(AndroidFolderConnection.Folder, ".replaced-20261207-000000-cccccccc"));
        Assert.True(AndroidFolderConnection.MoveIntoPlace(Filled(169), 169));
        AndroidFolderConnection.SweepLeftovers();
        Assert.False(Directory.Exists(killed));
        Assert.Equal(["168", "169"], Names());
        AndroidFolderConnection.RemoveImportFolder(AndroidFolderConnection.BuildFolder(168));
        Assert.True(Directory.Exists(AndroidFolderConnection.BuildFolder(168)));
        Assert.True(Directory.Exists(AndroidFolderConnection.BuildFolder(169)));
        Assert.False(Directory.Exists(stale));
    }

    [Fact]
    public void ABuildHoldingAJunctionIsNotRemoved()
    {
        using var builds = new AndroidBuildFixture();
        string target = builds.Write("keep.txt", [4, 2]);
        Assert.True(AndroidFolderConnection.MoveIntoPlace(Filled(167), 167));
        string link = Path.Combine(AndroidFolderConnection.BuildFolder(167), "linked");
        var start = new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{builds.Folder}\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
        using (Process made = Process.Start(start)!)
        {
            made.WaitForExit(10000);
        }
        Assert.True(Directory.Exists(link));
        Assert.Equal((true, false, true), AndroidFolderConnection.RemoveBuild(167));
        Assert.Equal([4, 2], File.ReadAllBytes(target));
        Directory.Delete(link);
        Assert.Equal((true, true, false), AndroidFolderConnection.RemoveBuild(167));
        Assert.Equal((false, false, false), AndroidFolderConnection.RemoveBuild(167));
        Assert.Equal([4, 2], File.ReadAllBytes(target));
    }
}
