// FILE: launcher/Tests/Connections/SteamConnectionTests.cs
// WHAT: Tests that Steam's library and app manifest files are read with shared reading (a file Steam holds open for writing is still read), and that a missing file gives null.
// ROLE: Tests
// TALKS TO: launcher/Core/Connections/SteamConnection.cs

using EEH.Core.Connections;
using Xunit;

namespace EEH.Tests;

public sealed class SteamConnectionTests : IDisposable
{
    private const string LibraryText = "\"libraryfolders\" { \"0\" { \"path\" \"C:\\\\Steam\" } }";
    private readonly string steam = Path.Combine(Path.GetTempPath(), $"eeh-steam-{Guid.NewGuid():N}");

    private string LibraryFile => Path.Combine(steam, "steamapps", "libraryfolders.vdf");

    [Fact]
    public void ALibraryFileSteamHoldsOpenForWritingIsStillRead()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(LibraryFile)!);
        File.WriteAllText(LibraryFile, LibraryText);
        using var steamHandle = new FileStream(LibraryFile, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);

        Assert.Equal(LibraryText, SteamConnection.ReadLibraryFolders(steam));
    }

    [Fact]
    public void AMissingAppManifestIsNull()
    {
        Assert.Null(SteamConnection.ReadAppManifest(steam));
    }

    public void Dispose()
    {
        if (Directory.Exists(steam))
        {
            Directory.Delete(steam, recursive: true);
        }
    }
}
