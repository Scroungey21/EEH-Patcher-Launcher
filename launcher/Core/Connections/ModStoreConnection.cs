// FILE: launcher/Core/Connections/ModStoreConnection.cs
// WHAT: The installed mods in the launcher's data folder (Phase 6, BUILD_PROMPT 5.4, 7.2): mods/<id>/installed.json naming the current version, mods/<id>/<version>/ holding eeh-mod.json, store.json and files/<game path>; a version is written into <version>.writing/, renamed into place, then installed.json is replaced; an uninstall renames mods/<id> to <id>.deleting first. Left-over .writing and .deleting folders and versions installed.json does not name are removed by the next store operation (under mods/operation.lock).
// ROLE: Connections
// TALKS TO: launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/ExtractOutputConnection.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/JsonFileConnection.cs, launcher/Core/Shapes/ModInstalledRecord.cs, launcher/Core/Shapes/ModStoreRecord.cs
// EDIT HERE: the folder and file names are the constants in SETUP. Never writes outside <data folder>\mods.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.IO;
using EEH.Core.Shapes;

namespace EEH.Core.Connections;

public static class ModStoreConnection
{
    public const string FolderName = "mods";
    private const string InstalledFileName = "installed.json";
    private const string ManifestFileName = "eeh-mod.json";
    private const string StoreFileName = "store.json";
    private const string FilesFolderName = "files";
    private const string WritingSuffix = ".writing";
    private const string DeletingSuffix = ".deleting";
    private const int MaximumManifestBytes = 256 * 1024;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static string Folder => Path.Combine(DataFolderConnection.Root, FolderName);

    public static string ModFolder(string id) => Path.Combine(Folder, id);

    public static string VersionFolder(string id, string version) => Path.Combine(ModFolder(id), version);

    // The stored bytes of one game path of a version (forward slashes in the path become folders).
    public static string FilePathOf(string id, string version, string gamePath) => FilePathIn(VersionFolder(id, version), gamePath);

    public static string? PayloadFolder(string id, string version, string subfolder) =>
        ExtractOutputConnection.SafeTarget(Folder, $"{id}/{version}/{FilesFolderName}/{subfolder}");

    public static string FilePathIn(string versionFolder, string gamePath) => Path.Combine([versionFolder, FilesFolderName, .. gamePath.Split('/')]);

    // The child folder names of mods/ that can be mod ids (the caller drops reserved names); none while the folder is missing.
    public static IReadOnlyList<string> FolderNames() => FileSystemConnection.FolderNames(Folder);

    // mods/<id>/installed.json; null when missing or unreadable (logged).
    public static ModInstalledRecord? ReadInstalled(string id) => ReadJson<ModInstalledRecord>(Path.Combine(ModFolder(id), InstalledFileName));

    // mods/<id>/<version>/store.json; null when missing or unreadable (logged).
    public static ModStoreRecord? ReadStoreRecord(string id, string version) => ReadJson<ModStoreRecord>(Path.Combine(VersionFolder(id, version), StoreFileName));

    // The stored eeh-mod.json bytes of a version (the rules check them again); null when missing, too large or unreadable.
    public static byte[]? ReadManifestBytes(string id, string version)
    {
        string path = Path.Combine(VersionFolder(id, version), ManifestFileName);
        try
        {
            return File.Exists(path) && new FileInfo(path).Length <= MaximumManifestBytes ? File.ReadAllBytes(path) : null;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"ModStoreConnection.ReadManifestBytes: could not read {path}: {problem.Message}");
            return null;
        }
    }

    private static T? ReadJson<T>(string path) where T : class => JsonFileConnection.Read<T>(path, "ModStoreConnection.ReadJson").Value;

    // A fresh, empty mods/<id>/<version>.writing/ (a left one removed first); null when it cannot be made.
    public static string? BeginVersion(string id, string version)
    {
        string writing = VersionFolder(id, version) + WritingSuffix;
        try
        {
            DeleteFolder(writing);
            Directory.CreateDirectory(Path.Combine(writing, FilesFolderName));
            return writing;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"ModStoreConnection.BeginVersion: could not make {writing}: {problem.Message}");
            return null;
        }
    }

    // Makes the folders of a stored file's path inside a version being written; false when Windows refuses.
    public static bool PrepareFile(string filePath)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
            return true;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"ModStoreConnection.PrepareFile: could not make the folder of {filePath}: {problem.Message}");
            return false;
        }
    }

    // eeh-mod.json (its exact bytes) and store.json into a version being written; false when either write fails.
    public static bool WriteVersionFiles(string writing, byte[] manifest, ModStoreRecord record)
    {
        try
        {
            FileSystemConnection.WriteBytesDurable(Path.Combine(writing, ManifestFileName), manifest, keepPrevious: false);
            FileSystemConnection.WriteBytesDurable(Path.Combine(writing, StoreFileName), JsonFileConnection.BytesOf(record), keepPrevious: false);
            return true;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"ModStoreConnection.WriteVersionFiles: could not write into {writing}: {problem.Message}");
            return false;
        }
    }

    // The written version moved into place (a version folder already there is renamed to .deleting first and removed after), then installed.json
    // names it. False when a rename or the write fails (the old version stays when its rename failed).
    public static bool FinishVersion(string id, string version, string writing)
    {
        string target = VersionFolder(id, version);
        string deleting = target + DeletingSuffix;
        try
        {
            DeleteFolder(deleting);
            if (Directory.Exists(target))
            {
                Directory.Move(target, deleting);
            }
            Directory.Move(writing, target);
            byte[] installed = JsonFileConnection.BytesOf(new ModInstalledRecord(version));
            FileSystemConnection.WriteBytesDurable(Path.Combine(ModFolder(id), InstalledFileName), installed, keepPrevious: false);
            DeleteFolder(deleting);
            DataFolderConnection.AppendLogLine($"ModStoreConnection.FinishVersion: {id} {version} stored in {target}");
            return true;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"ModStoreConnection.FinishVersion: could not store {id} {version}: {problem.Message}");
            return false;
        }
    }

    // A version being written that will not be kept (a refusal or a failure after the extraction started).
    public static void AbandonVersion(string writing) => TryDeleteFolder(writing);

    // mods/<id>/ renamed to <id>.deleting, then removed. False when the rename fails (nothing changed); a removal that fails is finished by the next sweep.
    public static bool RemoveMod(string id)
    {
        string folder = ModFolder(id);
        string deleting = folder + DeletingSuffix;
        try
        {
            DeleteFolder(deleting);
            Directory.Move(folder, deleting);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"ModStoreConnection.RemoveMod: could not rename {folder}: {problem.Message}");
            return false;
        }
        TryDeleteFolder(deleting);
        DataFolderConnection.AppendLogLine($"ModStoreConnection.RemoveMod: removed {folder}");
        return true;
    }

    // Removes every .writing and .deleting folder under mods/ and, per mod, every version folder installed.json does not name. The caller holds the
    // mods lock and passes the ids it read (a mod whose installed.json does not read keeps its versions).
    public static void SweepLeftovers(IReadOnlyDictionary<string, string> currentVersions)
    {
        foreach (string name in FolderNames().Where(IsLeftover))
        {
            TryDeleteFolder(Path.Combine(Folder, name));
        }
        foreach ((string id, string version) in currentVersions)
        {
            foreach (string name in FileSystemConnection.FolderNames(ModFolder(id)).Where(name => IsLeftover(name) || !string.Equals(name, version, StringComparison.OrdinalIgnoreCase)))
            {
                TryDeleteFolder(Path.Combine(ModFolder(id), name));
            }
        }
    }

    private static bool IsLeftover(string name) => name.EndsWith(WritingSuffix, StringComparison.OrdinalIgnoreCase) || name.EndsWith(DeletingSuffix, StringComparison.OrdinalIgnoreCase);

    private static void DeleteFolder(string folder)
    {
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static void TryDeleteFolder(string folder)
    {
        try
        {
            DeleteFolder(folder);
            DataFolderConnection.AppendLogLine($"ModStoreConnection: removed the left-over folder {folder}");
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"ModStoreConnection: could not remove {folder}: {problem.Message}");
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/ModsActions.cs and the other mod actions)
}
