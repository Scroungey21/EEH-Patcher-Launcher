// FILE: launcher/Tests/Connections/GameBackupConnectionTests.cs
// WHAT: Tests the game-file backups in the test data folder: a backup is written, checked and renamed with its backup.json (an absent helper recorded absent); a manifest whose hashes do not match the live files leaves nothing; .writing folders are taken ids and are cleared; a backup.json naming a path instead of a file name reads but is not a complete record (BackupRules.IsCompleteManifest), and one carrying unknown keys does not read. The game is only read.
// ROLE: Tests
// TALKS TO: launcher/Core/Connections/GameBackupConnection.cs, launcher/Core/Rules/BackupRules.cs, launcher/Core/Shapes/BackupFile.cs, launcher/Core/Shapes/BackupManifest.cs, launcher/Core/Shapes/PatchOperation.cs, launcher/Tests/Actions/GameFolderFixture.cs, launcher/Tests/Actions/PatchLifecycleCollection.cs

using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

[Collection(PatchLifecycleCollection.Name)]
public class GameBackupConnectionTests
{
    private const string Assembly = "Assembly-CSharp.dll";
    private const string Helper = "EEHOffline.dll";

    // An id no other test uses (a stamp from a year far ahead, with a random second).
    private static string UniqueId() => $"2199{Random.Shared.Next(1, 12):00}{Random.Shared.Next(1, 28):00}_{Random.Shared.Next(0, 24):00}{Random.Shared.Next(0, 60):00}{Random.Shared.Next(0, 60):00}";

    private static BackupManifest ManifestOf(GameFolderFixture game, string id)
    {
        var files = new[]
        {
            new BackupFile(Assembly, true, new FileInfo(game.GamePath(GameFolderFixture.LivePath)).Length, game.HashOfGameFile(GameFolderFixture.LivePath)),
            game.HashOfGameFile(GameFolderFixture.HelperPath) is { } helper
                ? new BackupFile(Helper, true, new FileInfo(game.GamePath(GameFolderFixture.HelperPath)).Length, helper)
                : new BackupFile(Helper, false, null, null),
        };
        return new BackupManifest(id, DateTimeOffset.UtcNow, PatchOperation.Repair, null, game.Folder, game.HashOfGameFile(GameFolderFixture.OriginalPath), files);
    }

    private static void Remove(string id)
    {
        foreach (string folder in new[] { GameBackupConnection.FolderOf(id), GameBackupConnection.FolderOf(id) + ".writing" })
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    [Fact]
    public void ABackupIsWrittenCheckedAndReadBack()
    {
        using var game = new GameFolderFixture(withRestoration: false);
        File.Delete(game.GamePath(GameFolderFixture.HelperPath));
        IReadOnlyDictionary<string, string> before = game.Snapshot();
        string id = UniqueId();
        try
        {
            string? folder = GameBackupConnection.Create(ManifestOf(game, id), game.Folder);

            Assert.Equal(GameBackupConnection.FolderOf(id), folder);
            Assert.False(Directory.Exists(folder + ".writing"));
            Assert.Equal(GameFolderFixture.Hash(GameFolderFixture.EarlierBuild), GameFolderFixture.Hash(File.ReadAllBytes(GameBackupConnection.FilePath(id, Assembly))));
            Assert.False(File.Exists(GameBackupConnection.FilePath(id, Helper)));
            BackupManifest read = GameBackupConnection.ReadManifest(id)!;
            Assert.Equal(id, read.Id);
            Assert.False(read.Files.Single(file => file.Name == Helper).Present);
            Assert.Contains(id, GameBackupConnection.ExistingIds());
            Assert.Equal(before, game.Snapshot());
        }
        finally
        {
            Remove(id);
        }
    }

    [Fact]
    public void AManifestThatDoesNotMatchTheLiveFilesLeavesNoBackup()
    {
        using var game = new GameFolderFixture(withRestoration: false);
        string id = UniqueId();
        BackupManifest manifest = ManifestOf(game, id);
        BackupManifest wrong = manifest with { Files = [manifest.Files[0] with { Sha256 = new string('0', 64) }, manifest.Files[1]] };
        try
        {
            Assert.Null(GameBackupConnection.Create(wrong, game.Folder));
            Assert.False(Directory.Exists(GameBackupConnection.FolderOf(id)));
            Assert.False(Directory.Exists(GameBackupConnection.FolderOf(id) + ".writing"));
        }
        finally
        {
            Remove(id);
        }
    }

    [Fact]
    public void AWritingFolderIsATakenIdAndIsCleared()
    {
        string id = UniqueId();
        Directory.CreateDirectory(GameBackupConnection.FolderOf(id) + ".writing");
        try
        {
            Assert.Contains(id, GameBackupConnection.TakenIds());
            Assert.DoesNotContain(id, GameBackupConnection.ExistingIds());

            GameBackupConnection.RemoveStaleWriting();

            Assert.False(Directory.Exists(GameBackupConnection.FolderOf(id) + ".writing"));
        }
        finally
        {
            Remove(id);
        }
    }

    [Theory]
    [InlineData("..\\\\Assembly-CSharp.dll", false)]
    [InlineData("sub/Assembly-CSharp.dll", false)]
    [InlineData("C:Assembly-CSharp.dll", false)]
    [InlineData("Assembly-CSharp.dll", true)]
    public void ABackupJsonMustNameBareFiles(string name, bool accepted)
    {
        string id = UniqueId();
        Directory.CreateDirectory(GameBackupConnection.FolderOf(id));
        File.WriteAllText(Path.Combine(GameBackupConnection.FolderOf(id), "backup.json"),
            $"{{\"id\":\"{id}\",\"createdUtc\":\"2026-12-06T14:03:01+00:00\",\"reason\":\"repair\",\"rolledBackTo\":null,\"installFolder\":\"C:\\\\Game\",\"originalSha256\":null," +
            $"\"files\":[{{\"name\":\"{name}\",\"present\":true,\"size\":1,\"sha256\":\"AA\"}}]}}");
        try
        {
            Assert.NotNull(GameBackupConnection.ReadManifest(id));
            Assert.Equal(accepted, BackupRules.IsCompleteManifest(GameBackupConnection.ReadManifest(id)));
        }
        finally
        {
            Remove(id);
        }
    }

    [Fact]
    public void ABackupJsonWithUnknownKeysIsRefused()
    {
        string id = UniqueId();
        Directory.CreateDirectory(GameBackupConnection.FolderOf(id));
        File.WriteAllText(Path.Combine(GameBackupConnection.FolderOf(id), "backup.json"),
            $"{{\"id\":\"{id}\",\"createdUtc\":\"2026-12-06T14:03:01+00:00\",\"reason\":\"repair\",\"installFolder\":\"C:\\\\Game\",\"files\":[],\"extra\":1}}");
        try
        {
            Assert.Null(GameBackupConnection.ReadManifest(id));
        }
        finally
        {
            Remove(id);
        }
    }
}
