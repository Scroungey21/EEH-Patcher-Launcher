// FILE: launcher/Tests/Rules/AndroidManifestRulesTests.cs
// WHAT: Tests the binary manifest reader on test-written AXML: UTF-16 and UTF-8 pools, a resource map or names only, versionCode as decimal, hex or string, a split; and plain problems (never an exception) for text XML, a cut-short file at every length, a damaged pool, a missing package, code or name, another first element, a file over 4 MiB, values over the length cap, and a crafted pool (many offsets or attributes on one huge string) read in under 1 MB of allocation.
// ROLE: Tests
// TALKS TO: launcher/Core/Rules/AndroidManifestRules.cs, launcher/Core/Shapes/AndroidManifestFacts.cs, launcher/Tests/Rules/BinaryManifestWriter.cs

using System.Text;
using EEH.Core.Rules;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public class AndroidManifestRulesTests
{
    [Theory]
    [InlineData(false, true, false)]
    [InlineData(true, true, false)]
    [InlineData(false, false, false)]
    [InlineData(true, false, true)]
    public void TheFactsAreRead(bool utf8, bool resourceMap, bool hexType)
    {
        byte[] bytes = BinaryManifestWriter.Write("com.gamevil.elements", 167, "1.6.7", utf8: utf8, resourceMap: resourceMap, hexType: hexType);
        Assert.Equal((new AndroidManifestFacts("com.gamevil.elements", 167, "1.6.7", null), (string?)null), AndroidManifestRules.Read(bytes));
    }

    [Fact]
    public void ASplitAndAStringVersionCodeAreRead()
    {
        byte[] bytes = BinaryManifestWriter.Write("com.gamevil.elements", 0, "1.6.7", split: "config.arm64_v8a", versionCodeText: "914");
        Assert.Equal(new AndroidManifestFacts("com.gamevil.elements", 914, "1.6.7", "config.arm64_v8a"), AndroidManifestRules.Read(bytes).Facts);
    }

    [Fact]
    public void EveryCutShortLengthIsAProblemNotAnException()
    {
        byte[] bytes = BinaryManifestWriter.Write("com.gamevil.elements", 167, "1.6.7", split: "config.xx");
        for (int length = 0; length < bytes.Length; length++)
        {
            (AndroidManifestFacts? facts, string? problem) = AndroidManifestRules.Read(bytes[..length]);
            Assert.Null(facts);
            Assert.False(string.IsNullOrEmpty(problem), $"length {length}");
        }
    }

    [Fact]
    public void ADamagedPoolOrRandomBytesAreProblems()
    {
        byte[] bytes = BinaryManifestWriter.Write("com.gamevil.elements", 167, "1.6.7");
        byte[] hugeCount = (byte[])bytes.Clone();
        hugeCount[BinaryManifestWriter.PoolOffset + 8] = 0xFF;
        hugeCount[BinaryManifestWriter.PoolOffset + 9] = 0xFF;
        Assert.Contains("damaged", AndroidManifestRules.Read(hugeCount).Problem);
        byte[] badOffset = (byte[])bytes.Clone();
        badOffset[BinaryManifestWriter.PoolOffset + 28 + 3] = 0x7F;
        Assert.Contains("damaged", AndroidManifestRules.Read(badOffset).Problem);
        var random = new Random(9);
        for (int round = 0; round < 200; round++)
        {
            byte[] noise = (byte[])bytes.Clone();
            noise[random.Next(8, noise.Length)] = (byte)random.Next(256);
            noise[random.Next(8, noise.Length)] = (byte)random.Next(256);
            (AndroidManifestFacts? facts, string? problem) = AndroidManifestRules.Read(noise);
            Assert.True(facts is not null || problem is not null);
        }
    }

    [Fact]
    public void MissingValuesAndOtherFilesAreNamed()
    {
        Assert.Equal("its AndroidManifest.xml is not a binary Android manifest", AndroidManifestRules.Read(Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?><manifest/>")).Problem);
        Assert.Contains("does not name its package", AndroidManifestRules.Read(BinaryManifestWriter.Write(null, 167, "1.6.7")).Problem);
        Assert.Contains("version code above 0", AndroidManifestRules.Read(BinaryManifestWriter.Write("p.q", 0, "1.6.7")).Problem);
        Assert.Contains("version code above 0", AndroidManifestRules.Read(BinaryManifestWriter.Write("p.q", 0, "1.6.7", versionCodeText: "abc")).Problem);
        Assert.Contains("version name", AndroidManifestRules.Read(BinaryManifestWriter.Write("p.q", 167, null)).Problem);
        Assert.Contains("no <manifest> element", AndroidManifestRules.Read(BinaryManifestWriter.Write("p.q", 167, "1", element: "application")).Problem);
        Assert.Contains("larger than 4 MiB", AndroidManifestRules.Read(new byte[AndroidManifestRules.MaximumBytes + 1]).Problem);
    }

    // Finding 24: a pool whose many offsets all point at one 2 MB string, and a <manifest> with many attributes valued by it. The reader must refuse it
    // without decoding the string: the old reader decoded every pool entry (about 200 MB here); this one stays under 1 MB, less than one decode.
    [Theory]
    [InlineData(100, 1)]
    [InlineData(0, 60_000)]
    [InlineData(100, 60_000)]
    public void AHugePoolStringIsNeverDecoded(int repeatedOffsets, int packageAttributes)
    {
        byte[] bytes = BinaryManifestWriter.Bomb(1_000_000, repeatedOffsets, packageAttributes);
        Assert.True(bytes.Length <= AndroidManifestRules.MaximumBytes, bytes.Length.ToString());
        AndroidManifestRules.Read(BinaryManifestWriter.Write("p.q", 1, "1"));
        long before = GC.GetAllocatedBytesForCurrentThread();
        (AndroidManifestFacts? facts, string? problem) = AndroidManifestRules.Read(bytes);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Null(facts);
        Assert.Equal("its AndroidManifest.xml does not name its package", problem);
        Assert.True(allocated < 1_000_000, $"{allocated:N0} bytes allocated");
    }

    // A package longer than MaximumValueCharacters is not a package; one at the cap is read.
    [Fact]
    public void ValuesAreCapped()
    {
        string atCap = "p." + new string('q', AndroidManifestRules.MaximumValueCharacters - 2);
        Assert.Equal(atCap, AndroidManifestRules.Read(BinaryManifestWriter.Write(atCap, 1, "1")).Facts!.Package);
        Assert.Contains("does not name its package", AndroidManifestRules.Read(BinaryManifestWriter.Write(atCap + "q", 1, "1")).Problem);
    }
}