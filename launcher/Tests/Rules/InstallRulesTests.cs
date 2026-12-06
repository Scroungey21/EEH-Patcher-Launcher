// FILE: launcher/Tests/Rules/InstallRulesTests.cs
// WHAT: Tests the detect rules: the engine version from the real mainData header bytes, 32 or 64 bit from a minimal executable header, Steam's library and app manifest text, and the candidate order.
// ROLE: Tests
// TALKS TO: launcher/Core/Rules/InstallRules.cs, launcher/Core/Shapes/InstallSource.cs, launcher/Tests/Actions/GameFolderFixture.cs

using EEH.Core.Rules;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public class InstallRulesTests
{
    [Fact]
    public void TheRealMainDataHeaderReadsAsUnity463()
    {
        Assert.Equal("4.6.3f1", InstallRules.EngineVersion(GameFolderFixture.MainDataHeader));
    }

    [Fact]
    public void AnUnknownFormatOrATruncatedHeaderGivesNoVersion()
    {
        byte[] newer = (byte[])GameFolderFixture.MainDataHeader.Clone();
        newer[11] = 22;

        Assert.Null(InstallRules.EngineVersion(newer));
        Assert.Null(InstallRules.EngineVersion(GameFolderFixture.MainDataHeader.AsSpan(0, 16)));
        Assert.Null(InstallRules.EngineVersion(GameFolderFixture.MainDataHeader.AsSpan(0, 24)));
        Assert.Null(InstallRules.EngineVersion([]));
    }

    [Fact]
    public void AVersionWithUnprintableBytesIsRejected()
    {
        byte[] header = (byte[])GameFolderFixture.MainDataHeader.Clone();
        header[22] = 0x07;

        Assert.Null(InstallRules.EngineVersion(header));
    }

    [Theory]
    [InlineData((ushort)0x014C, 32)]
    [InlineData((ushort)0x8664, 64)]
    public void TheMachineFieldGivesTheBits(ushort machine, int bits)
    {
        Assert.Equal(bits, InstallRules.ExecutableBits(GameFolderFixture.ExecutableHeader(machine)));
    }

    [Fact]
    public void AnUnknownMachineOrGarbageGivesNoBits()
    {
        Assert.Null(InstallRules.ExecutableBits(GameFolderFixture.ExecutableHeader(0x01C4)));
        Assert.Null(InstallRules.ExecutableBits("not an executable at all, just text that is long enough to read"u8));
        byte[] badOffset = GameFolderFixture.ExecutableHeader(0x014C);
        badOffset[0x3C] = 0xF0;
        Assert.Null(InstallRules.ExecutableBits(badOffset));
        Assert.Null(InstallRules.ExecutableBits([]));
    }

    [Fact]
    public void LibraryFoldersGiveEveryPathUnescaped()
    {
        string text = "\"libraryfolders\"\n{\n";
        string[] paths = [@"C:\\Program Files (x86)\\Steam", @"G:\\SteamLibrary", @"F:\\SteamLibrary", @"H:\\SteamLibrary", @"E:\\SteamLibrary", @"S:\\SteamLibrary"];
        for (int index = 0; index < paths.Length; index++)
        {
            text += $"\t\"{index}\"\n\t{{\n\t\t\"path\"\t\t\"{paths[index]}\"\n\t\t\"label\"\t\t\"\"\n\t\t\"apps\"\n\t\t{{\n\t\t\t\"228980\"\t\t\"499302859\"\n\t\t}}\n\t}}\n";
        }
        text += "}\n";

        IReadOnlyList<string> libraries = InstallRules.SteamLibraryPaths(text);

        Assert.Equal([@"C:\Program Files (x86)\Steam", @"G:\SteamLibrary", @"F:\SteamLibrary", @"H:\SteamLibrary", @"E:\SteamLibrary", @"S:\SteamLibrary"], libraries);
    }

    // The old format: numbered keys whose values are the extra libraries (the Steam folder itself is added by the action).
    [Fact]
    public void TheOldLibraryFoldersFormatGivesItsNumberedValues()
    {
        string text = "\"LibraryFolders\"\n{\n\t\"TimeNextStatsReport\"\t\t\"1764950000\"\n\t\"ContentStatsID\"\t\t\"-123\"\n\t\"1\"\t\t\"D:\\\\SteamLibrary\"\n\t\"2\"\t\t\"E:\\\\Games\\\\Steam\"\n}\n";

        Assert.Equal([@"D:\SteamLibrary", @"E:\Games\Steam"], InstallRules.SteamLibraryPaths(text));
    }

    // Only the key "path" inside a numbered library block counts: not a label whose value is "path", not a commented-out line.
    [Fact]
    public void APathValueOrACommentIsNotALibrary()
    {
        string text = "\"libraryfolders\"\n{\n\t\"0\"\n\t{\n\t\t\"label\"\t\t\"path\"\n\t\t// \"path\"\t\t\"G:\\\\commented\"\n\t\t\"path\"\t\t\"F:\\\\x\"\n\t}\n}\n";

        Assert.Equal([@"F:\x"], InstallRules.SteamLibraryPaths(text));
    }

    [Fact]
    public void EscapedQuotesStayInThePath()
    {
        string text = "\"libraryfolders\"\n{\n\t\"0\"\n\t{\n\t\t\"path\"\t\t\"E:\\\\Games \\\"quoted\\\" lib\"\n\t}\n}\n";

        Assert.Equal([@"E:\Games ""quoted"" lib"], InstallRules.SteamLibraryPaths(text));
    }

    // The folder name must stay inside steamapps\common: a rooted, drive or ".." value is refused.
    [Theory]
    [InlineData(@"C:\\Windows")]
    [InlineData(@"..\\..\\x")]
    [InlineData(@"\\\\server\\share")]
    [InlineData(@"Game\\..\\..\\x")]
    [InlineData(".")]
    public void AnInstallDirectoryOutsideCommonIsRefused(string value)
    {
        string manifest = $"\"AppState\"\n{{\n\t\"installdir\"\t\t\"{value}\"\n}}\n";

        Assert.Null(InstallRules.SteamInstallDirectory(manifest));
    }

    [Fact]
    public void AnAppManifestGivesItsInstallDirectory()
    {
        string manifest = "\"AppState\"\n{\n\t\"appid\"\t\t\"410490\"\n\t\"name\"\t\t\"Elements: Epic Heroes\"\n\t\"installdir\"\t\t\"Elements Epic Heroes\"\n}\n";

        Assert.Equal("Elements Epic Heroes", InstallRules.SteamInstallDirectory(manifest));
        Assert.Null(InstallRules.SteamInstallDirectory("\"AppState\"\n{\n}\n"));
    }

    [Fact]
    public void AnArgumentIsUsedAlone()
    {
        var candidates = InstallRules.Candidates(@"D:\Game", @"E:\Last", [@"F:\Steam\steamapps\common\Game"]);

        Assert.Equal([(@"D:\Game", InstallSource.Argument)], candidates);
    }

    [Fact]
    public void WithoutAnArgumentTheLastUsedFolderComesFirstThenSteamWithoutDuplicates()
    {
        var candidates = InstallRules.Candidates(null, @"E:\Last\", [@"e:/last", @"F:\Steam\Game", @"f:\steam\game\", ""]);

        Assert.Equal([(@"E:\Last\", InstallSource.LastUsed), (@"F:\Steam\Game", InstallSource.SteamLibrary)], candidates);
    }

    [Fact]
    public void NothingKnownGivesNoCandidates()
    {
        Assert.Empty(InstallRules.Candidates(null, null, []));
    }
}
