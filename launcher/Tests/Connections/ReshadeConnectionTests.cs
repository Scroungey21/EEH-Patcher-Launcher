// FILE: launcher/Tests/Connections/ReshadeConnectionTests.cs
// WHAT: Tests the ReShade connection in a scratch folder (never the real game folder): the two files seen, a rename both ways, no rename over an existing file, the one kept copy of the DLL in the test data folder's backups\reshade named by its hash, a .writing file a killed copy left swept by the next copy, and a read-only d3d9.dll kept as a writable copy.
// ROLE: Tests
// TALKS TO: launcher/Core/Connections/ReshadeConnection.cs, launcher/Tests/TestDataFolder.cs, launcher/Tests/Actions/SavesCollection.cs

using System.Security.Cryptography;
using EEH.Core.Connections;
using Xunit;

namespace EEH.Tests;

[Collection(SavesCollection.Name)]
public class ReshadeConnectionTests
{
    [Fact]
    public void RenamesBothWaysNeverOverAFileAndKeepsOneCopy()
    {
        string folder = ScratchFolder();
        try
        {
            byte[] bytes = "a stand-in ReShade d3d9.dll"u8.ToArray();
            File.WriteAllBytes(Path.Combine(folder, "d3d9.dll"), bytes);
            Assert.Equal((true, false), ReshadeConnection.Files(folder));
            Assert.True(ReshadeConnection.KeepCopy(folder, true, out string? sha256));
            Assert.Equal(Convert.ToHexString(SHA256.HashData(bytes)), sha256);
            string kept = Path.Combine(ReshadeConnection.BackupFolder, sha256 + ".dll");
            Assert.Equal(bytes, File.ReadAllBytes(kept));
            Assert.StartsWith(TestDataFolder.Folder, kept, StringComparison.OrdinalIgnoreCase);
            Assert.True(ReshadeConnection.KeepCopy(folder, true, out _));
            Assert.True(ReshadeConnection.Rename(folder, false));
            Assert.Equal((false, true), ReshadeConnection.Files(folder));
            Assert.Equal(sha256, ReshadeConnection.Sha256Of(folder, false));
            Assert.True(ReshadeConnection.Rename(folder, true));
            File.WriteAllBytes(Path.Combine(folder, "d3d9.dll.eeh-disabled"), "another"u8.ToArray());
            Assert.False(ReshadeConnection.Rename(folder, false));
            Assert.Equal(bytes, File.ReadAllBytes(Path.Combine(folder, "d3d9.dll")));
            Assert.Equal("another"u8.ToArray(), File.ReadAllBytes(Path.Combine(folder, "d3d9.dll.eeh-disabled")));
            File.Delete(Path.Combine(folder, "d3d9.dll"));
            Assert.False(ReshadeConnection.KeepCopy(folder, true, out _));
            Assert.Equal(("d3d9.dll", "d3d9.dll.eeh-disabled"), (ReshadeConnection.NameOf(true), ReshadeConnection.NameOf(false)));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    // Review finding 28: a kill during the copy left <sha>.dll.writing; the next copy sweeps it. A read-only d3d9.dll gives a writable kept copy.
    [Fact]
    public void SweepsALeftWritingFileAndKeepsAWritableCopyOfAReadOnlyDll()
    {
        string folder = ScratchFolder();
        try
        {
            byte[] bytes = Guid.NewGuid().ToByteArray();
            string dll = Path.Combine(folder, "d3d9.dll");
            File.WriteAllBytes(dll, bytes);
            File.SetAttributes(dll, FileAttributes.ReadOnly);
            Directory.CreateDirectory(ReshadeConnection.BackupFolder);
            string left = Path.Combine(ReshadeConnection.BackupFolder, "0123456789ABCDEF.dll.writing");
            File.WriteAllBytes(left, [1, 2, 3]);
            Assert.True(ReshadeConnection.KeepCopy(folder, true, out string? sha256));
            Assert.False(File.Exists(left));
            string kept = Path.Combine(ReshadeConnection.BackupFolder, sha256 + ".dll");
            Assert.False(File.GetAttributes(kept).HasFlag(FileAttributes.ReadOnly));
            File.Delete(kept);
            File.SetAttributes(dll, FileAttributes.Normal);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static string ScratchFolder()
    {
        string folder = Path.Combine(Path.GetTempPath(), $"eeh-reshade-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        return folder;
    }
}
