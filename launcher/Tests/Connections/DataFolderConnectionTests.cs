// FILE: launcher/Tests/Connections/DataFolderConnectionTests.cs
// WHAT: Tests the art folder swap of extract-art in temporary folders: the new art replaces the old, the old is kept as art.previous, a failed swap leaves the art folder as it was, RemoveStaging deletes only staging folders, every staging name is new, an EEH_DATA_FOLDER inside a game install falls back to the standard folder, and a large launcher.log is rotated.
// ROLE: Tests
// TALKS TO: launcher/Core/Connections/DataFolderConnection.cs, launcher/Tests/Actions/GameFolderFixture.cs

using EEH.Core.Connections;
using Xunit;

namespace EEH.Tests;

public sealed class DataFolderConnectionTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), $"eeh-art-swap-{Guid.NewGuid():N}");

    private string ArtFolder => Path.Combine(root, "art");

    private static void WriteFile(string folder, string name, string text)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, name), text);
    }

    [Fact]
    public void SwapPutsTheStagingFolderInPlaceAndKeepsTheOldArt()
    {
        WriteFile(ArtFolder, "key-art.jpg", "old");
        string staging = DataFolderConnection.CreateArtStaging(ArtFolder)!;
        WriteFile(staging, "key-art.jpg", "new");

        bool swapped = DataFolderConnection.SwapArtFolder(staging, ArtFolder, out string? previous);

        Assert.True(swapped);
        Assert.Equal(ArtFolder + ".previous", previous);
        Assert.Equal("new", File.ReadAllText(Path.Combine(ArtFolder, "key-art.jpg")));
        Assert.Equal("old", File.ReadAllText(Path.Combine(previous!, "key-art.jpg")));
        Assert.False(Directory.Exists(staging));
    }

    [Fact]
    public void ASecondSwapReplacesTheOlderPreviousFolder()
    {
        WriteFile(ArtFolder + ".previous", "stale.txt", "oldest");
        WriteFile(ArtFolder, "key-art.jpg", "old");
        string staging = DataFolderConnection.CreateArtStaging(ArtFolder)!;
        WriteFile(staging, "key-art.jpg", "new");

        Assert.True(DataFolderConnection.SwapArtFolder(staging, ArtFolder, out string? previous));
        Assert.False(File.Exists(Path.Combine(previous!, "stale.txt")));
        Assert.Equal("old", File.ReadAllText(Path.Combine(previous!, "key-art.jpg")));
    }

    [Fact]
    public void WithoutOldArtThereIsNoPreviousFolder()
    {
        string staging = DataFolderConnection.CreateArtStaging(ArtFolder)!;
        WriteFile(staging, "key-art.jpg", "new");

        Assert.True(DataFolderConnection.SwapArtFolder(staging, ArtFolder, out string? previous));
        Assert.Null(previous);
        Assert.False(Directory.Exists(ArtFolder + ".previous"));
    }

    [Fact]
    public void WithoutOldArtAnExistingPreviousFolderIsKept()
    {
        WriteFile(ArtFolder + ".previous", "key-art.jpg", "last good copy");
        string staging = DataFolderConnection.CreateArtStaging(ArtFolder)!;
        WriteFile(staging, "key-art.jpg", "new");

        Assert.True(DataFolderConnection.SwapArtFolder(staging, ArtFolder, out string? previous));
        Assert.Null(previous);
        Assert.Equal("new", File.ReadAllText(Path.Combine(ArtFolder, "key-art.jpg")));
        Assert.Equal("last good copy", File.ReadAllText(Path.Combine(ArtFolder + ".previous", "key-art.jpg")));
    }

    [Fact]
    public void AFailedSwapLeavesTheArtFolderAsItWas()
    {
        WriteFile(ArtFolder, "key-art.jpg", "old");
        string vanished = ArtFolder + ".staging-20261206-000000";

        bool swapped = DataFolderConnection.SwapArtFolder(vanished, ArtFolder, out string? previous);

        Assert.False(swapped);
        Assert.Null(previous);
        Assert.Equal("old", File.ReadAllText(Path.Combine(ArtFolder, "key-art.jpg")));
        Assert.False(Directory.Exists(ArtFolder + ".previous"));
    }

    [Fact]
    public void RemoveStagingDeletesOnlyStagingFolders()
    {
        WriteFile(ArtFolder, "key-art.jpg", "old");
        string staging = DataFolderConnection.CreateArtStaging(ArtFolder)!;
        WriteFile(staging, "key-art.jpg", "half written");

        DataFolderConnection.RemoveStaging(ArtFolder);
        DataFolderConnection.RemoveStaging(staging);

        Assert.True(File.Exists(Path.Combine(ArtFolder, "key-art.jpg")));
        Assert.False(Directory.Exists(staging));
    }

    // Two staging folders made in the same second never share a name, and an existing name is refused rather than reused.
    [Fact]
    public void EachStagingFolderIsNew()
    {
        string first = DataFolderConnection.CreateArtStaging(ArtFolder)!;
        string second = DataFolderConnection.CreateArtStaging(ArtFolder)!;

        Assert.NotEqual(first, second);
        Assert.True(Directory.Exists(first) && Directory.Exists(second));
    }

    // EEH_DATA_FOLDER inside a game install (or inside a folder of it) falls back to the standard folder, which gets the one log line; nothing is
    // written in the install. The "standard" folder here is this test's own.
    [Fact]
    public void ARequestedDataFolderInsideAnInstallFallsBackToTheStandardOne()
    {
        using var game = new GameFolderFixture(parent: root);
        string standard = Path.Combine(root, "standard");
        string inside = Path.Combine(game.Folder, "data");

        Assert.Equal(standard, DataFolderConnection.ChooseRoot(inside, standard));
        Assert.Equal(standard, DataFolderConnection.ChooseRoot(game.Folder, standard));
        Assert.False(Directory.Exists(inside));
        Assert.Contains("lies in the game install", File.ReadAllText(Path.Combine(standard, "launcher.log")));
        string elsewhere = Path.Combine(root, "elsewhere");
        Assert.Equal(elsewhere, DataFolderConnection.ChooseRoot(elsewhere, standard));
        Assert.Equal(standard, DataFolderConnection.ChooseRoot(null, standard));
    }

    // launcher.log past 5 MB becomes launcher.previous.log and a new launcher.log starts with the next line.
    [Fact]
    public void ALargeLogIsRotated()
    {
        using var game = new GameFolderFixture(parent: root);
        string standard = Path.Combine(root, "standard");
        Directory.CreateDirectory(standard);
        string log = Path.Combine(standard, "launcher.log");
        File.WriteAllBytes(log, new byte[5 * 1024 * 1024 + 1]);

        DataFolderConnection.ChooseRoot(Path.Combine(game.Folder, "data"), standard);

        Assert.Equal(5 * 1024 * 1024 + 1, new FileInfo(Path.Combine(standard, "launcher.previous.log")).Length);
        Assert.True(new FileInfo(log).Length < 1024);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(root, recursive: true);
        }
        catch (DirectoryNotFoundException)
        {
        }
    }
}
