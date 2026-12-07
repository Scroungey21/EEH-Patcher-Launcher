// FILE: launcher/Core/Connections/SaveFolderConnection.cs
// WHAT: One folder in the SaveGuard layout anywhere (a save backup, a stored slot, a deleted profile's backup, a harness export, an old restoration run folder or fixture): save_registry.reg, persistent\ (eeh_local.db and the rest of LocalLow but Logs), had_key.txt ("1" or "0", no newline), backup.json and profile.json. Lists and hashes its files, reads and writes had_key.txt, backup.json and profile.json, and copies the layout to another folder.
// ROLE: Connections
// TALKS TO: launcher/Core/Shapes/Profile.cs, launcher/Core/Shapes/SaveBackupManifest.cs, launcher/Core/Shapes/SaveFile.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/PersistentFolderConnection.cs
// EDIT HERE: the file names are the constants in SETUP (SaveGuard's names; launcher/ARCHITECTURE.md section 7).

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.IO;
using System.Text;
using System.Text.Json;
using EEH.Core.Shapes;

namespace EEH.Core.Connections;

public static class SaveFolderConnection
{
    public const string RegistryFileName = "save_registry.reg";
    public const string PersistentFolderName = "persistent";
    public const string HadKeyFileName = "had_key.txt";
    public const string ManifestFileName = "backup.json";
    public const string ProfileFileName = "profile.json";
    private const string WritingSuffix = ".writing";
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static string RegistryFile(string folder) => Path.Combine(folder, RegistryFileName);

    public static string PersistentFolder(string folder) => Path.Combine(folder, PersistentFolderName);

    public static string DatabaseFile(string folder) => PersistentFolderConnection.DatabasePath(PersistentFolder(folder));

    public static bool Exists(string folder) => Directory.Exists(folder);

    public static bool HasRegistryFile(string folder) => File.Exists(RegistryFile(folder));

    public static bool HasDatabase(string folder) => File.Exists(DatabaseFile(folder));

    public static string? DatabaseSha256(string folder) => FileSystemConnection.Sha256OfFile(DatabaseFile(folder));

    // True when the folder does not exist, or exists and holds nothing.
    public static bool IsEmptyOrMissing(string folder)
    {
        return !Directory.Exists(folder) || !Directory.EnumerateFileSystemEntries(folder).Any();
    }

    // True when the folder holds at least one of save_registry.reg, persistent\ and had_key.txt.
    public static bool HasSaveLayout(string folder)
    {
        return Directory.Exists(folder)
            && (File.Exists(RegistryFile(folder)) || Directory.Exists(PersistentFolder(folder)) || File.Exists(Path.Combine(folder, HadKeyFileName)));
    }

    // Every file in the folder (any depth) except the top-level backup.json, with forward-slash relative paths, size and SHA-256, ordinal by path; a
    // file that cannot be read gets an empty hash (it then never matches).
    public static IReadOnlyList<SaveFile> HashFiles(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return [];
        }
        string root = Path.GetFullPath(folder);
        return Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Select(path => (Path: path, Relative: Path.GetRelativePath(root, path).Replace('\\', '/')))
            .Where(file => !string.Equals(file.Relative, ManifestFileName, StringComparison.OrdinalIgnoreCase))
            .OrderBy(file => file.Relative, StringComparer.Ordinal)
            .Select(file => new SaveFile(file.Relative, FileSystemConnection.SizeOf(file.Path) ?? -1, FileSystemConnection.Sha256OfFile(file.Path) ?? string.Empty))
            .ToList();
    }

    // Writes had_key.txt as the single byte "1" or "0" (no BOM, no newline), creating the folder.
    public static bool WriteHadKey(string folder, string text)
    {
        return WriteBytes(Path.Combine(folder, HadKeyFileName), Encoding.ASCII.GetBytes(text));
    }

    public static SaveBackupManifest? ReadManifest(string folder) => ReadJson<SaveBackupManifest>(Path.Combine(folder, ManifestFileName));

    public static bool HasManifest(string folder) => File.Exists(Path.Combine(folder, ManifestFileName));

    public static bool WriteManifest(string folder, SaveBackupManifest manifest)
    {
        return WriteBytes(Path.Combine(folder, ManifestFileName), JsonSerializer.SerializeToUtf8Bytes(manifest, Indented));
    }

    public static Profile? ReadProfile(string folder) => ReadJson<Profile>(Path.Combine(folder, ProfileFileName));

    // Writes profile.json through profile.json.writing and a move.
    public static bool WriteProfile(string folder, Profile profile)
    {
        return WriteBytes(Path.Combine(folder, ProfileFileName), JsonSerializer.SerializeToUtf8Bytes(profile, Indented));
    }

    // Copies save_registry.reg, persistent\ (everything in it) and had_key.txt of source into target (created); backup.json and profile.json are not
    // copied. Write times are kept. False on any failure.
    public static bool CopyLayout(string source, string target)
    {
        try
        {
            Directory.CreateDirectory(target);
            CopyFileWhenPresent(RegistryFile(source), RegistryFile(target));
            CopyFileWhenPresent(Path.Combine(source, HadKeyFileName), Path.Combine(target, HadKeyFileName));
            if (Directory.Exists(PersistentFolder(source)))
            {
                CopyTree(PersistentFolder(source), PersistentFolder(target));
            }
            DataFolderConnection.AppendLogLine($"SaveFolderConnection.CopyLayout: {source} -> {target}");
            return true;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"SaveFolderConnection.CopyLayout: could not copy {source} to {target}: {problem.Message}");
            return false;
        }
    }

    private static void CopyFileWhenPresent(string source, string target)
    {
        if (File.Exists(source))
        {
            File.Copy(source, target, overwrite: false);
        }
    }

    private static void CopyTree(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (string file in Directory.EnumerateFiles(source))
        {
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)), overwrite: false);
        }
        foreach (string child in Directory.EnumerateDirectories(source))
        {
            CopyTree(child, Path.Combine(target, Path.GetFileName(child)));
        }
    }

    private static T? ReadJson<T>(string path) where T : class
    {
        string? text = FileSystemConnection.ReadSharedText(path);
        try
        {
            return text is null ? null : JsonSerializer.Deserialize<T>(text);
        }
        catch (JsonException problem)
        {
            DataFolderConnection.AppendLogLine($"SaveFolderConnection: could not read {path}: {problem.Message}");
            return null;
        }
    }

    private static bool WriteBytes(string path, byte[] bytes)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path + WritingSuffix, bytes);
            File.Move(path + WritingSuffix, path, overwrite: true);
            return true;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"SaveFolderConnection: could not write {path}: {problem.Message}");
            return false;
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by the save and profile actions)
}
