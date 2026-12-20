// FILE: launcher/Core/Connections/ExtractOutputConnection.cs
// WHAT: The folder the user chose for an extraction (BUILD_PROMPT 5.6): its full and resolved path, its parent, creating it, its free space, the per-folder lock (a file in the temporary folder, never in the user's folder), the hash of an existing target, the write of one file (a "<name>.eeh-writing" file beside it, then a move; overwriting only when asked) and the manifest eeh-extract.json. It never deletes or moves anything of the user's: the only file it removes is its own .eeh-writing file.
// ROLE: Connections
// TALKS TO: launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Shapes/ExtractManifest.cs, launcher/Core/Connections/UnityAssetFileConnection.cs, launcher/Core/Shapes/ExtractedItem.cs
// EDIT HERE: WritingSuffix, the lock folder name and MaximumManifestBytes are the constants in SETUP; the disk-full HRESULTs are DiskFullResults.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EEH.Core.Shapes;

namespace EEH.Core.Connections;

public static class ExtractOutputConnection
{
    public static string Engine => $"EEH.Core {typeof(ExtractOutputConnection).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]}";
    public const string DiskFull = "disk-full";
    public const string Blocked = "blocked";
    public const string WritingSuffix = ".eeh-writing";
    private const string LocksFolderName = "EEHRestoration-extract-locks";
    private const int MaximumManifestBytes = 32 * 1024 * 1024;
    private static readonly int[] DiskFullResults = [unchecked((int)0x80070070), unchecked((int)0x80070027)];
    private static readonly JsonSerializerOptions ManifestFormat = new() { WriteIndented = true };

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The full path of a folder given by the user; null when it is not a usable path.
    public static string? FullFolder(string folder)
    {
        try
        {
            return Path.IsPathFullyQualified(folder) ? Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) : null;
        }
        catch (Exception problem) when (problem is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    public static string FinalPath(string folder) => FileSystemConnection.FinalPath(folder);

    // The folder that holds folder (null for a drive root) and whether it exists.
    public static bool ParentExists(string folder) => Path.GetDirectoryName(folder) is string parent && Directory.Exists(parent);

    // The folder of the program that is running (eeh-core or the app), full.
    public static string ProgramFolder => Path.TrimEndingDirectorySeparator(Path.GetFullPath(AppContext.BaseDirectory));

    public static string ManifestPath(string folder, string manifestName) => Path.Combine(folder, manifestName);

    // Creates the folder itself (its parent must exist); true when it exists afterwards.
    public static bool CreateFolder(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            return Directory.Exists(folder);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"ExtractOutputConnection.CreateFolder: could not create {folder}: {problem.Message}");
            return false;
        }
    }

    public static long? FreeBytes(string folder) => FileSystemConnection.FreeBytesAt(folder);

    // An exclusive lock for one output folder, keyed by the SHA-256 of its resolved path, in the temporary folder; null when another extract holds it.
    public static IDisposable? HoldLock(string finalFolder)
    {
        string key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(finalFolder.ToUpperInvariant())))[..32];
        return DataFolderConnection.HoldLockFile(Path.Combine(Path.GetTempPath(), LocksFolderName, key + ".lock"), "ExtractOutputConnection.HoldLock");
    }

    // The SHA-256 (lower-case hex) of the file at folder/relative; null when no file is there. A folder in the way reads as "a file is there".
    public static string? ExistingSha256(string folder, string relative)
    {
        string? path = SafeTarget(folder, relative);
        if (path is null)
        {
            return Blocked;
        }
        if (Directory.Exists(path))
        {
            return "folder";
        }
        return File.Exists(path) ? FileSystemConnection.Sha256OfFile(path) ?? "unreadable" : null;
    }

    // Writes bytes as folder/relative through "<target>.eeh-writing" (created new; a stale one from a crash is removed first) and a move.
    // replace false never overwrites. Returns null on success, DiskFull when the drive is full, or a sentence.
    public static string? WriteFile(string folder, string relative, byte[] bytes, bool replace, string? expectedHash = null)
    {
        string? target = SafeTarget(folder, relative);
        if (target is null)
        {
            return $"The output path is unsafe: {relative}.";
        }
        return WriteTarget(target, bytes, replace, expectedHash);
    }

    private static string? WriteTarget(string target, byte[] bytes, bool replace, string? expectedHash)
    {
        string writing = target + "." + Guid.NewGuid().ToString("N")[..8] + WritingSuffix;
        bool created = false;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            WriteBytes(writing, bytes, ref created);
            if (expectedHash is not null && !string.Equals(FileSystemConnection.Sha256OfFile(target), expectedHash, StringComparison.OrdinalIgnoreCase))
            {
                return $"The existing file changed while extraction was writing: {target}.";
            }
            File.Move(writing, target, overwrite: replace);
            return null;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"ExtractOutputConnection.WriteFile: could not write {target}: {problem.Message}");
            return DiskFullResults.Contains(problem.HResult) ? DiskFull : $"{target} could not be written: {problem.Message}";
        }
        finally
        {
            if (created)
            {
                FileSystemConnection.DeleteQuietly(writing);
            }
        }
    }

    private static void WriteBytes(string path, byte[] bytes, ref bool created)
    {
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        created = true;
        stream.Write(bytes);
    }

    // The folder's manifest; null when there is none or it cannot be read (too large, not JSON).
    public static ExtractManifest? ReadManifest(string folder, string manifestName, string? expectedHash = null, bool requireAllItems = false)
    {
        string? path = SafeTarget(folder, manifestName);
        try
        {
            byte[]? bytes = path is null ? null : ReadBounded(path, MaximumManifestBytes);
            if (bytes is null || (expectedHash is not null && !string.Equals(Hash(bytes), expectedHash, StringComparison.OrdinalIgnoreCase)))
            {
                return null;
            }
            ExtractManifest? manifest = JsonSerializer.Deserialize<ExtractManifest>(bytes);
            if (manifest is not { Version: 1, Items: not null }) return null;
            ExtractedItem[] items = manifest.Items.Where(item => item is not null && !string.IsNullOrWhiteSpace(item.RelativePath)).ToArray();
            return requireAllItems && items.Length != manifest.Items.Count ? null : manifest with { Items = items };
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            DataFolderConnection.AppendLogLine($"ExtractOutputConnection.ReadManifest: {path} cannot be read: {problem.Message}");
            return null;
        }
    }

    // Writes the manifest the same way as any file (a .eeh-writing file, then a move over the old one); null on success, else as WriteFile.
    public static string? WriteManifest(string folder, string manifestName, ExtractManifest manifest, string? expectedHash)
    {
        return WriteFile(folder, manifestName, JsonSerializer.SerializeToUtf8Bytes(manifest, ManifestFormat),
            replace: expectedHash is not null, expectedHash);
    }

    public static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    public static string? SafeTarget(string folder, string relative)
    {
        string[] parts = relative.Split('/');
        if (parts.Any(part => part.Length == 0 || part is "." or ".." || part.EndsWith('.') || part.EndsWith(' ') ||
            part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0))
        {
            return null;
        }
        string current = folder;
        foreach (string part in parts)
        {
            current = Path.Combine(current, part);
            if (FileSystemConnection.IsLink(current))
            {
                return null;
            }
        }
        return current;
    }

    public static byte[]? ReadBounded(string path, int maximumBytes)
    {
        long? length = UnityAssetFileConnection.Length(path);
        return length is > 0 && length <= maximumBytes
            ? UnityAssetFileConnection.ReadBytes(path, 0, (int)length.Value)
            : null;
    }

    public static string Join(string folder, string name) => Path.Combine(folder, name);

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/AssetExtractActions.cs)
}
