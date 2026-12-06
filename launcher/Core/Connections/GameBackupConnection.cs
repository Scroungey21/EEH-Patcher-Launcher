// FILE: launcher/Core/Connections/GameBackupConnection.cs
// WHAT: The launcher's game-file backups in <data folder>\backups\game\<id>\ (BUILD_PROMPT 6.2, 7.6): writes one backup of the two patch files through <id>.writing (copy, record, read back, compare, rename), lists the finished ones, reads their backup.json and hashes their files. Never touches the game folder except to read the two patch files.
// ROLE: Connections
// TALKS TO: launcher/Core/Shapes/BackupFile.cs, launcher/Core/Shapes/BackupManifest.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/GameFolderConnection.cs
// EDIT HERE: the folder and file names are the constants in SETUP; the write steps are Create, in order (launcher/DECISIONS.md, Phase 2 backups).

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.IO;
using System.Text.Json;
using EEH.Core.Shapes;

namespace EEH.Core.Connections;

public static class GameBackupConnection
{
    private const string BackupsFolderName = "backups";
    private const string GameFolderName = "game";
    private const string ManifestFileName = "backup.json";
    private const string WritingSuffix = ".writing";
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static string BackupRoot => Path.Combine(DataFolderConnection.Root, BackupsFolderName, GameFolderName);

    // Every folder name under backups\game, finished or still .writing.
    public static IReadOnlyList<string> ExistingNames()
    {
        return FileSystemConnection.FolderNames(BackupRoot);
    }

    // Every id already in use: the finished folders and the .writing ones without their suffix (a new id must not collide with either).
    public static IReadOnlyList<string> TakenIds()
    {
        return ExistingNames()
            .Select(name => name.EndsWith(WritingSuffix, StringComparison.OrdinalIgnoreCase) ? name[..^WritingSuffix.Length] : name)
            .ToList();
    }

    // The finished backups' ids (folders that are not .writing).
    public static IReadOnlyList<string> ExistingIds()
    {
        return ExistingNames().Where(name => !name.EndsWith(WritingSuffix, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    public static string FolderOf(string id) => Path.Combine(BackupRoot, id);

    public static string FilePath(string id, string fileName) => Path.Combine(BackupRoot, id, fileName);

    // Writes the backup the manifest describes (its hashes were taken from the live files just before): <id>.writing, a copy of each present file,
    // backup.json, then each copy and each live file hashed again and compared with the manifest, the rename to <id>, and backup.json read back.
    // Returns the finished folder, or null after removing the .writing folder when any step fails; the game is only read.
    public static string? Create(BackupManifest manifest, string install)
    {
        string writing = FolderOf(manifest.Id) + WritingSuffix;
        string finished = FolderOf(manifest.Id);
        try
        {
            Directory.CreateDirectory(writing);
            CopyFiles(manifest, install, writing);
            File.WriteAllText(Path.Combine(writing, ManifestFileName), JsonSerializer.Serialize(manifest, Indented));
            string? problem = CopiesProblem(manifest, install, writing);
            if (problem is not null)
            {
                return Abandon(writing, problem);
            }
            Directory.Move(writing, finished);
            return ReadManifest(manifest.Id) is null ? Abandon(finished, "backup.json does not read back") : Finished(finished);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            return Abandon(writing, problem.Message);
        }
    }

    private static void CopyFiles(BackupManifest manifest, string install, string writing)
    {
        foreach (BackupFile file in manifest.Files.Where(file => file.Present))
        {
            string source = GameFolderConnection.LocalPath(install, $"{GameFolderConnection.ManagedPath}/{file.Name}");
            using var reading = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var written = new FileStream(Path.Combine(writing, file.Name), FileMode.CreateNew, FileAccess.Write, FileShare.None);
            reading.CopyTo(written);
            written.Flush(flushToDisk: true);
        }
    }

    // The first difference between the manifest and the copies or the live files (a live file that changed while it was copied fails too); null when none.
    private static string? CopiesProblem(BackupManifest manifest, string install, string writing)
    {
        foreach (BackupFile file in manifest.Files)
        {
            string live = GameFolderConnection.LocalPath(install, $"{GameFolderConnection.ManagedPath}/{file.Name}");
            string copy = Path.Combine(writing, file.Name);
            bool copyRight = file.Present ? Same(FileSystemConnection.Sha256OfFile(copy), file.Sha256) : !File.Exists(copy);
            bool liveRight = file.Present ? Same(FileSystemConnection.Sha256OfFile(live), file.Sha256) : !File.Exists(live);
            if (!copyRight || !liveRight)
            {
                return $"{file.Name} {(copyRight ? "changed in the game while it was copied" : "did not copy with the hash it was read with")}";
            }
        }
        return null;
    }

    private static string Finished(string folder)
    {
        DataFolderConnection.AppendLogLine($"GameBackupConnection.Create: wrote and checked {folder}");
        return folder;
    }

    private static string? Abandon(string folder, string why)
    {
        DataFolderConnection.AppendLogLine($"GameBackupConnection.Create: {folder} failed ({why}); removing it");
        try
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"GameBackupConnection.Create: could not remove {folder}: {problem.Message}");
        }
        return null;
    }

    // The backup.json of a finished backup as read; null when it is missing or not JSON of the record's shape (unknown keys are refused). Whether the record
    // is complete (id, install folder, plain file names) is decided by launcher/Core/Rules/BackupRules.cs IsCompleteManifest before any of it is used.
    public static BackupManifest? ReadManifest(string id)
    {
        string path = Path.Combine(FolderOf(id), ManifestFileName);
        string? text = FileSystemConnection.ReadSharedText(path);
        try
        {
            return text is null ? null : JsonSerializer.Deserialize<BackupManifest>(text);
        }
        catch (JsonException problem)
        {
            DataFolderConnection.AppendLogLine($"GameBackupConnection.ReadManifest: could not read {path}: {problem.Message}");
            return null;
        }
    }

    // The named files of a backup as they are now (present, size, SHA-256).
    public static IReadOnlyList<BackupFile> ReadFiles(string id, IEnumerable<string> fileNames)
    {
        return fileNames.Select(fileName =>
        {
            string path = FilePath(id, fileName);
            bool present = FileSystemConnection.Exists(path);
            return new BackupFile(fileName, present, present ? FileSystemConnection.SizeOf(path) : null, present ? FileSystemConnection.Sha256OfFile(path) : null);
        }).ToList();
    }

    // Deletes the .writing folders a killed backup left behind (they are never listed and never complete).
    public static void RemoveStaleWriting()
    {
        foreach (string name in ExistingNames().Where(name => name.EndsWith(WritingSuffix, StringComparison.OrdinalIgnoreCase)))
        {
            Abandon(Path.Combine(BackupRoot, name), "left by an earlier run");
        }
    }

    private static bool Same(string? first, string? second)
    {
        return first is not null && second is not null && string.Equals(first, second, StringComparison.OrdinalIgnoreCase);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/PatchWriteActions.cs and launcher/Core/Actions/BackupActions.cs)
}
