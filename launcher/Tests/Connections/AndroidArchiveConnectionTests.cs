// FILE: launcher/Tests/Connections/AndroidArchiveConnectionTests.cs
// WHAT: Tests the archive side on test-written zips: entries listed with names exactly as stored (unsafe ones included), manifest.json and AndroidManifest.xml read with their limits, an entry extracted with its CRC-32 checked (a flipped data byte refused, no file left), a missing entry, a cut-short or non-zip file named as damaged.
// ROLE: Tests
// TALKS TO: launcher/Core/Connections/AndroidArchiveConnection.cs, launcher/Core/Shapes/ArchiveEntry.cs, launcher/Core/Shapes/TransferOutcome.cs, launcher/Tests/Actions/AndroidBuildFixture.cs, launcher/Tests/Rules/BinaryManifestWriter.cs

using System.Security.Cryptography;
using System.Text;
using EEH.Core.Connections;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public sealed class AndroidArchiveConnectionTests : IDisposable
{
    private readonly AndroidBuildFixture builds = new();

    public void Dispose() => builds.Dispose();

    [Fact]
    public void EntriesAreListedAsStored()
    {
        string xapk = builds.Xapk("x.xapk", [("manifest.json", "{}"u8.ToArray()), ("../evil.apk", [1]), ("dup.apk", [2]), ("dup.apk", [3]), ("a\\b.obb", [4])]);
        (IReadOnlyList<ArchiveEntry>? entries, string? problem) = AndroidArchiveConnection.ListEntries(xapk);
        Assert.Null(problem);
        Assert.NotNull(entries);
        Assert.Equal(["manifest.json", "../evil.apk", "dup.apk", "dup.apk", "a\\b.obb"], entries.Select(entry => entry.Name));
        Assert.Equal(2L, entries[0].Length);
    }

    [Fact]
    public void TextAndManifestsAreReadWithinLimits()
    {
        string xapk = builds.Xapk("x.xapk", [("manifest.json", Encoding.UTF8.GetBytes("\uFEFF{\"a\":1}"))]);
        Assert.Equal("{\"a\":1}", AndroidArchiveConnection.ReadEntryText(xapk, "manifest.json", 100).Text);
        Assert.Contains("larger than 3 bytes", AndroidArchiveConnection.ReadEntryText(xapk, "manifest.json", 3).Problem);
        Assert.Equal("the archive has no entry other.json", AndroidArchiveConnection.ReadEntryText(xapk, "other.json", 100).Problem);
        string apk = builds.Apk("e.apk");
        Assert.Equal(BinaryManifestWriter.Write(AndroidBuildFixture.Package, AndroidBuildFixture.Code, AndroidBuildFixture.Name), AndroidArchiveConnection.ReadManifestBytes(apk, 4 * 1024 * 1024).Bytes);
        Assert.Equal("its AndroidManifest.xml is larger than 4 MiB", AndroidArchiveConnection.ReadManifestBytes(apk, 10).Problem);
        Assert.Equal("it has no AndroidManifest.xml", AndroidArchiveConnection.ReadManifestBytes(xapk, 100).Problem);
    }

    [Fact]
    public void AnEntryIsExtractedWithItsCrcChecked()
    {
        byte[] data = AndroidBuildFixture.Filler(200_000, 11);
        string xapk = builds.Xapk("x.xapk", [("main.obb", data)]);
        string target = Path.Combine(builds.Folder, "out.obb");
        TransferOutcome outcome = AndroidArchiveConnection.ExtractEntry(xapk, "main.obb", target, null, CancellationToken.None);
        Assert.Equal((true, Convert.ToHexString(SHA256.HashData(data))), (outcome.Ok, outcome.Sha256));
        File.Delete(target);
        byte[] bytes = File.ReadAllBytes(xapk);
        int at = bytes.AsSpan().IndexOf(data.AsSpan(0, 64)) + 1000;
        bytes[at] ^= 0x5A;
        string flipped = builds.Write("flipped.xapk", bytes);
        TransferOutcome damaged = AndroidArchiveConnection.ExtractEntry(flipped, "main.obb", target, null, CancellationToken.None);
        Assert.Equal((false, "the entry's CRC-32 does not match its data (the archive is damaged)"), (damaged.Ok, damaged.Problem));
        Assert.False(File.Exists(target));
        Assert.Equal("the archive has no entry gone.obb", AndroidArchiveConnection.ExtractEntry(xapk, "gone.obb", target, null, CancellationToken.None).Problem);
    }

    [Fact]
    public void ADamagedArchiveIsNamed()
    {
        string xapk = builds.StandardXapk();
        byte[] bytes = File.ReadAllBytes(xapk);
        string cut = builds.Write("cut.xapk", bytes[..(bytes.Length / 2)]);
        Assert.Null(AndroidArchiveConnection.ListEntries(cut).Entries);
        Assert.Equal("the archive is damaged or cut short", AndroidArchiveConnection.ListEntries(cut).Problem);
        Assert.Equal("the archive is damaged or cut short", AndroidArchiveConnection.ListEntries(builds.Write("text.xapk", "hello"u8.ToArray())).Problem);
        Assert.Equal("the archive is damaged or cut short", AndroidArchiveConnection.ReadManifestBytes(cut, 100).Problem);
    }
}
