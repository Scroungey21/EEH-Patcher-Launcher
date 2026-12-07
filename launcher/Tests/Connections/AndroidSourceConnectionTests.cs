// FILE: launcher/Tests/Connections/AndroidSourceConnectionTests.cs
// WHAT: Tests the source side on scratch files: a transfer hashes while writing and leaves the source untouched; a cancel, a short or long stream leave no partial file and an existing destination is refused and kept; progress reaches the length; the folder scan reads the top level and Android\obb\<package>\ only; a chosen path is made absolute.
// ROLE: Tests
// TALKS TO: launcher/Core/Connections/AndroidSourceConnection.cs, launcher/Core/Shapes/TransferOutcome.cs, launcher/Tests/Actions/AndroidBuildFixture.cs

using System.Security.Cryptography;
using EEH.Core.Connections;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public sealed class AndroidSourceConnectionTests : IDisposable
{
    private readonly AndroidBuildFixture builds = new();

    public void Dispose() => builds.Dispose();

    [Fact]
    public void ATransferHashesWhileWriting()
    {
        byte[] bytes = AndroidBuildFixture.Filler(3 * 1024 * 1024 + 17, 3);
        string source = builds.Write("big.obb", bytes);
        DateTime written = File.GetLastWriteTimeUtc(source);
        var seen = new List<long>();
        TransferOutcome outcome = AndroidSourceConnection.TransferFile(source, Path.Combine(builds.Folder, "out.bin"), seen.Add, CancellationToken.None);
        Assert.Equal((true, (long)bytes.Length, Convert.ToHexString(SHA256.HashData(bytes))), (outcome.Ok, outcome.Size, outcome.Sha256));
        Assert.Equal(bytes, File.ReadAllBytes(Path.Combine(builds.Folder, "out.bin")));
        Assert.Equal((0L, (long)bytes.Length), (seen[0], seen[^1]));
        Assert.Equal(bytes, File.ReadAllBytes(source));
        Assert.Equal(written, File.GetLastWriteTimeUtc(source));
    }

    [Fact]
    public void AFailedTransferLeavesNoPartialFile()
    {
        string source = builds.Obb("a.obb", 2 * 1024 * 1024);
        string target = Path.Combine(builds.Folder, "cancelled.bin");
        using var cancel = new CancellationTokenSource();
        TransferOutcome cancelled = AndroidSourceConnection.TransferFile(source, target, done => { if (done > 0) { cancel.Cancel(); } }, cancel.Token);
        Assert.True(cancelled.Cancelled);
        Assert.False(File.Exists(target));
        using (var stream = new MemoryStream(new byte[100]))
        {
            Assert.Contains("not the 200 it declares", AndroidSourceConnection.TransferStream(stream, 200, target, null, CancellationToken.None).Problem);
        }
        Assert.False(File.Exists(target));
        using (var stream = new MemoryStream(new byte[300]))
        {
            Assert.Contains("or more bytes, not the 200", AndroidSourceConnection.TransferStream(stream, 200, target, null, CancellationToken.None).Problem);
        }
        Assert.False(File.Exists(target));
        string existing = builds.Write("existing.bin", [1, 2, 3]);
        Assert.False(AndroidSourceConnection.TransferFile(source, existing, null, CancellationToken.None).Ok);
        Assert.Equal([1, 2, 3], File.ReadAllBytes(existing));
        Assert.False(AndroidSourceConnection.TransferFile(Path.Combine(builds.Folder, "missing.obb"), Path.Combine(builds.Folder, "x.bin"), null, CancellationToken.None).Ok);
    }

    [Fact]
    public void TheScanReadsTheTopLevelAndTheObbFolderOnly()
    {
        builds.Apk("Elements.apk");
        builds.Obb("main.167.com.gamevil.elements.obb");
        builds.Obb("patch.167.com.gamevil.elements.obb", subfolder: @"Android\obb\com.gamevil.elements");
        builds.Obb("deep.obb", subfolder: @"other\folder");
        builds.Write("readme.txt", [1]);
        var found = AndroidSourceConnection.ScanFolder(builds.Folder, "com.gamevil.elements")!;
        Assert.Equal(["Elements.apk", "main.167.com.gamevil.elements.obb", "patch.167.com.gamevil.elements.obb"], found.Select(item => item.Name).Order(StringComparer.Ordinal));
        Assert.All(found, item => Assert.Equal(new FileInfo(item.Path).Length, item.Size));
        Assert.Null(AndroidSourceConnection.ScanFolder(Path.Combine(builds.Folder, "nope"), "com.gamevil.elements"));
        Assert.Equal(Path.Combine(Environment.CurrentDirectory, "x.apk"), AndroidSourceConnection.FullPathOf("  x.apk "));
        Assert.Null(AndroidSourceConnection.FullPathOf("a\0b"));
    }
}
