// FILE: launcher/Tests/Connections/SaveFolderConnectionTests.cs
// WHAT: Tests the LocalLow and SaveGuard folder connections on scratch folders: the LocalLow copy skips every Logs folder (any case, any depth) and leaves an empty persistent folder when only logs exist, eeh_local.db is put in place and removed (a missing one counts as removed), had_key.txt is the single byte, the file hashes leave out the top-level backup.json only, and the layout copy leaves out backup.json and profile.json.
// ROLE: Tests
// TALKS TO: launcher/Core/Connections/PersistentFolderConnection.cs, launcher/Core/Connections/SaveFolderConnection.cs, launcher/Core/Shapes/SaveFile.cs, launcher/Tests/TestSaveLocation.cs

using EEH.Core.Connections;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public sealed class SaveFolderConnectionTests : IDisposable
{
    private readonly string root = Path.Combine(TestSaveLocation.RunFolder, "folders-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
    }

    private string Write(string relative, string text)
    {
        string path = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    [Fact]
    public void TheLocalLowCopySkipsEveryLogsFolder()
    {
        Write(@"local\eeh_local.db", "db");
        Write(@"local\Logs\Log#1.txt", "log");
        Write(@"local\logs\other.txt", "log");
        Write(@"local\Sub\LOGS\deep.txt", "log");
        Write(@"local\Sub\keep.txt", "keep");
        Assert.True(PersistentFolderConnection.CopyInto(Path.Combine(root, "local"), Path.Combine(root, "copy")));
        string[] copied = Directory.EnumerateFiles(Path.Combine(root, "copy"), "*", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(Path.Combine(root, "copy"), path)).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal([@"Sub\keep.txt", "eeh_local.db"], copied);
    }

    [Fact]
    public void OnlyLogsGiveAnEmptyPersistentFolder()
    {
        Write(@"local\Logs\Log#1.txt", "log");
        Assert.True(PersistentFolderConnection.CopyInto(Path.Combine(root, "local"), Path.Combine(root, "copy")));
        Assert.True(Directory.Exists(Path.Combine(root, "copy")));
        Assert.Empty(Directory.EnumerateFileSystemEntries(Path.Combine(root, "copy")));
    }

    [Fact]
    public void TheDatabaseIsPutInPlaceAndRemoved()
    {
        string source = Write(@"source\eeh_local.db", "new database");
        string folder = Path.Combine(root, "live");
        Write(@"live\Logs\Log#1.txt", "log");
        Assert.True(PersistentFolderConnection.PutDatabase(source, folder));
        Assert.Equal("new database", File.ReadAllText(PersistentFolderConnection.DatabasePath(folder)));
        Assert.False(File.Exists(PersistentFolderConnection.DatabasePath(folder) + ".eeh-writing"));
        Assert.True(PersistentFolderConnection.RemoveDatabase(folder));
        Assert.False(File.Exists(PersistentFolderConnection.DatabasePath(folder)));
        Assert.True(PersistentFolderConnection.RemoveDatabase(folder));
        Assert.True(PersistentFolderConnection.RemoveDatabase(Path.Combine(root, "never")));
        Assert.True(File.Exists(Path.Combine(folder, "Logs", "Log#1.txt")));
    }

    [Fact]
    public void HadKeyIsOneByte()
    {
        string folder = Path.Combine(root, "export");
        Assert.True(SaveFolderConnection.WriteHadKey(folder, "1"));
        Assert.Equal([(byte)'1'], File.ReadAllBytes(Path.Combine(folder, SaveFolderConnection.HadKeyFileName)));
    }

    [Fact]
    public void FileHashesLeaveOutTheTopLevelRecordOnly()
    {
        Write(@"backup\save_registry.reg", "reg");
        Write(@"backup\backup.json", "{}");
        Write(@"backup\persistent\backup.json", "{}");
        Write(@"backup\persistent\eeh_local.db", "db");
        IReadOnlyList<SaveFile> files = SaveFolderConnection.HashFiles(Path.Combine(root, "backup"));
        Assert.Equal(["persistent/backup.json", "persistent/eeh_local.db", "save_registry.reg"], files.Select(file => file.Path));
        Assert.Equal(3, files[2].Size);
        Assert.Equal(64, files[2].Sha256.Length);
        Assert.Empty(SaveFolderConnection.HashFiles(Path.Combine(root, "never")));
    }

    [Fact]
    public void TheLayoutCopyLeavesOutTheRecords()
    {
        Write(@"backup\save_registry.reg", "reg");
        Write(@"backup\had_key.txt", "1");
        Write(@"backup\backup.json", "{}");
        Write(@"backup\profile.json", "{}");
        Write(@"backup\persistent\eeh_local.db", "db");
        Assert.True(SaveFolderConnection.CopyLayout(Path.Combine(root, "backup"), Path.Combine(root, "copy")));
        Assert.Equal(["had_key.txt", "persistent/eeh_local.db", "save_registry.reg"], SaveFolderConnection.HashFiles(Path.Combine(root, "copy")).Select(file => file.Path));
        Assert.True(SaveFolderConnection.HasSaveLayout(Path.Combine(root, "copy")));
        Assert.False(SaveFolderConnection.HasSaveLayout(Path.Combine(root, "never")));
        Assert.True(SaveFolderConnection.IsEmptyOrMissing(Path.Combine(root, "never")));
        Assert.False(SaveFolderConnection.IsEmptyOrMissing(Path.Combine(root, "copy")));
    }
}
