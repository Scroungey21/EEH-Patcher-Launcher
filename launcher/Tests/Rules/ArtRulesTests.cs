// FILE: launcher/Tests/Rules/ArtRulesTests.cs
// WHAT: Tests the pure extract-art rules: which expected art files are missing or empty, whether a path lies inside a folder, and that the bridge's file names equal ExpectedFiles.
// ROLE: Tests
// TALKS TO: launcher/Core/Rules/ArtRules.cs, launcher/Core/Bridge/extract_art.py

using System.Text.RegularExpressions;
using EEH.Core.Rules;
using Xunit;

namespace EEH.Tests;

public class ArtRulesTests
{
    private static List<(string Name, long Size)> Complete() => ArtRules.ExpectedFiles.Select(name => (name, 100L)).ToList();

    [Fact]
    public void ACompleteFolderMissesNothingAndExtraFilesDoNotMatter()
    {
        var present = Complete();
        present.Add(("art.json", 351));

        Assert.Empty(ArtRules.MissingFiles(present));
    }

    [Fact]
    public void AnEmptyFolderMissesEveryFileInOrder()
    {
        Assert.Equal(ArtRules.ExpectedFiles, ArtRules.MissingFiles([]));
    }

    [Fact]
    public void AbsentAndEmptyFilesAreMissingInExpectedOrder()
    {
        var present = Complete().Where(file => file.Name is not "lithos.ttf" and not "key-art.jpg").ToList();
        present[present.FindIndex(file => file.Name == "hero-knight.png")] = ("hero-knight.png", 0);

        Assert.Equal(["key-art.jpg", "hero-knight.png", "lithos.ttf"], ArtRules.MissingFiles(present));
    }

    [Fact]
    public void NamesCompareWithoutCase()
    {
        var present = Complete().Select(file => (file.Name.ToUpperInvariant(), file.Size));

        Assert.Empty(ArtRules.MissingFiles(present));
    }

    [Theory]
    [InlineData(@"H:\Game", @"H:\Game", true)]
    [InlineData(@"H:\Game\art", @"H:\Game", true)]
    [InlineData(@"h:\game\epic_Data\art", @"H:\Game\", true)]
    [InlineData(@"H:/Game/art", @"H:\Game", true)]
    [InlineData(@"H:\Game\", @"H:\Game", true)]
    [InlineData(@"H:\Game Copy\art", @"H:\Game", false)]
    [InlineData(@"H:\Gamearts", @"H:\Game", false)]
    [InlineData(@"C:\Users\me\AppData\Local\EEHRestoration\art", @"H:\Game", false)]
    [InlineData(@"H:\", @"H:\Game", false)]
    public void InsideFolderMeansTheFolderOrBelowIt(string path, string folder, bool inside)
    {
        Assert.Equal(inside, ArtRules.IsInsideFolder(path, folder));
    }

    [Theory]
    [InlineData(@"H:\Game\art", @"H:\Game", true)]
    [InlineData(@"H:\Projects", @"H:\Projects\Game", true)]
    [InlineData(@"H:\", @"H:\Projects\Game", true)]
    [InlineData(@"H:\Game", @"H:\Game", true)]
    [InlineData(@"H:\Game Copy", @"H:\Game", false)]
    [InlineData(@"C:\Users\me\AppData\Local\EEHRestoration\art", @"H:\Projects\Game", false)]
    public void OverlapsInEitherDirection(string first, string second, bool overlaps)
    {
        Assert.Equal(overlaps, ArtRules.Overlaps(first, second));
        Assert.Equal(overlaps, ArtRules.Overlaps(second, first));
    }

    [Fact]
    public void OnlyArtFilesWithoutSubfoldersCountAsArt()
    {
        string[] files = [.. ArtRules.ExpectedFiles, "art.json", "Thumbs.db"];

        Assert.True(ArtRules.HoldsOnlyArt(files, []));
        Assert.True(ArtRules.HoldsOnlyArt([], []));
        Assert.True(ArtRules.HoldsOnlyArt(["KEY-ART.JPG"], []));
        Assert.False(ArtRules.HoldsOnlyArt([.. files, "notes.txt"], []));
        Assert.False(ArtRules.HoldsOnlyArt(files, ["saves"]));
    }

    // The files the bridge writes (its *_FILE constants but the summary, and each SPRITES key as .png) are exactly ArtRules.ExpectedFiles, so the two
    // lists of names cannot drift apart. The bridge is read as text, never run.
    [Fact]
    public void TheBridgeWritesExactlyTheExpectedFiles()
    {
        string bridge = File.ReadAllText(BridgePath());
        var constants = Regex.Matches(bridge, @"^(?<name>[A-Z_]+_FILE)\s*=\s*""(?<file>[^""]+)""", RegexOptions.Multiline)
            .Where(match => match.Groups["name"].Value != "SUMMARY_FILE")
            .Select(match => match.Groups["file"].Value);
        string sprites = Regex.Match(bridge, @"^SPRITES = \{(?<body>.*?)^\}", RegexOptions.Multiline | RegexOptions.Singleline).Groups["body"].Value;
        var spriteFiles = Regex.Matches(sprites, @"^\s+""(?<stem>[a-z-]+)"":", RegexOptions.Multiline).Select(match => match.Groups["stem"].Value + ".png");

        Assert.Equal(ArtRules.ExpectedFiles.Order(), constants.Concat(spriteFiles).Order());
    }

    private static string BridgePath()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            string path = Path.Combine(folder.FullName, "Core", "Bridge", "extract_art.py");
            if (File.Exists(path))
            {
                return path;
            }
        }
        throw new FileNotFoundException("launcher/Core/Bridge/extract_art.py was not found above the test binaries");
    }
}
