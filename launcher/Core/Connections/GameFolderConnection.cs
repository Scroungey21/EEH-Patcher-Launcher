// FILE: launcher/Core/Connections/GameFolderConnection.cs
// WHAT: The game install folder's layout (epic.exe, epic_Data, mainData, the Managed DLLs, output_log.txt, restoration\, _TextureUpscale\upscaled_png): finds those files and reads them through the file-system connection. The only writes are the patch's two files (Assembly-CSharp.dll and EEHOffline.dll in epic_Data\Managed), each through <file>.eeh-writing and a move; every other path, Assembly-CSharp.dll.orig above all, is refused.
// ROLE: Connections
// TALKS TO: launcher/Core/Shapes/BackupFile.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/DataFolderConnection.cs
// EDIT HERE: the folder and file names are the constants in SETUP. LocalPath is the one gate from a game-relative path to a real one; WritablePath is the one gate for writes (PatchFilePaths and their .eeh-writing names only).

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.IO;
using EEH.Core.Shapes;

namespace EEH.Core.Connections;

public static class GameFolderConnection
{
    public const string ExecutableName = "epic.exe";
    public const string DataFolderName = "epic_Data";
    public const string LiveAssemblyPath = "epic_Data/Managed/Assembly-CSharp.dll";
    public const string OriginalAssemblyPath = "epic_Data/Managed/Assembly-CSharp.dll.orig";
    public const string HelperPath = "epic_Data/Managed/EEHOffline.dll";
    public const string ManagedPath = "epic_Data/Managed";
    public const string TemporarySuffix = ".eeh-writing";
    private const string MainDataPath = "epic_Data/mainData";
    private const string OutputLogPathInside = "epic_Data/output_log.txt";
    private const string RestorationFolderName = "restoration";
    private const string UpscaledFolderPath = "_TextureUpscale/upscaled_png";
    private const string SecretFileName = "re-agent.yaml";
    private const int DataHeaderLength = 64;
    private const int ExecutableStartLength = 4096;

    // The only game files the launcher writes or removes, in this order everywhere (restoration/tools/deploy.py's FILES).
    public static readonly IReadOnlyList<string> PatchFilePaths = [LiveAssemblyPath, HelperPath];

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The folder as an absolute path without a trailing separator, so the same folder always prints the same way; null for an unusable path.
    public static string? FullFolder(string folder)
    {
        try
        {
            string full = Path.GetFullPath(folder.Trim());
            string trimmed = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return trimmed.Length == 0 || trimmed.EndsWith(':') ? full : trimmed;
        }
        catch (Exception problem) when (problem is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    // A folder is an install when it holds epic.exe and an epic_Data folder.
    public static bool IsInstall(string folder)
    {
        return File.Exists(Path.Combine(folder, ExecutableName)) && Directory.Exists(Path.Combine(folder, DataFolderName));
    }

    // Game-relative "a/b/c" to "<install>\a\b\c". Refuses rooted paths, "." or ".." segments and the secret re-agent.yaml (ArgumentException).
    public static string LocalPath(string install, string gameRelative)
    {
        string[] segments = gameRelative.Split('/', '\\');
        bool unsafePath = Path.IsPathRooted(gameRelative) || gameRelative.Contains(':')
            || segments.Any(segment => segment.Length == 0 || segment == "." || segment == "..");
        if (unsafePath)
        {
            throw new ArgumentException($"Not a game-relative path: {gameRelative}");
        }
        if (string.Equals(segments[^1], SecretFileName, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"{SecretFileName} is never read.");
        }
        return Path.Combine([install, .. segments]);
    }

    // The first 64 bytes of epic_Data\mainData (the Unity serialized-file header).
    public static byte[] ReadDataHeader(string install)
    {
        return FileSystemConnection.ReadStart(LocalPath(install, MainDataPath), DataHeaderLength);
    }

    // The first 4096 bytes of epic.exe (DOS and PE headers).
    public static byte[] ReadExecutableStart(string install)
    {
        return FileSystemConnection.ReadStart(Path.Combine(install, ExecutableName), ExecutableStartLength);
    }

    // <install>\restoration when it exists: the development copy's baseline, deploy backups, staging and verify runs.
    public static string? RestorationFolder(string install)
    {
        string folder = Path.Combine(install, RestorationFolderName);
        return Directory.Exists(folder) ? folder : null;
    }

    public static string? Sha256OfGameFile(string install, string gameRelative)
    {
        return FileSystemConnection.Sha256OfFile(LocalPath(install, gameRelative));
    }

    public static long? SizeOfGameFile(string install, string gameRelative)
    {
        return FileSystemConnection.SizeOf(LocalPath(install, gameRelative));
    }

    // Whether the file is there at all (a file that gave no hash may exist but be locked or denied).
    public static bool GameFileExists(string install, string gameRelative)
    {
        return FileSystemConnection.Exists(LocalPath(install, gameRelative));
    }

    public static string OutputLogPath(string install)
    {
        return LocalPath(install, OutputLogPathInside);
    }

    // <install>\epic_Data, the folder the art bridge reads.
    public static string DataFolder(string install)
    {
        return Path.Combine(install, DataFolderName);
    }

    // <install>\_TextureUpscale\upscaled_png when it exists (the 4x texture exports of this development copy), else null.
    public static string? UpscaledFolder(string install)
    {
        string folder = LocalPath(install, UpscaledFolderPath);
        return Directory.Exists(folder) ? folder : null;
    }

    // <install>\epic_Data\Managed, where the two patch files and the .orig live.
    public static string ManagedFolder(string install)
    {
        return LocalPath(install, ManagedPath);
    }

    // <install>\epic_Data\Managed\Assembly-CSharp.dll.orig: read by the patcher and copied by remove-patch, never written.
    public static string OriginalPath(string install)
    {
        return LocalPath(install, OriginalAssemblyPath);
    }

    // The bare file name of a game-relative path ("epic_Data/Managed/EEHOffline.dll" -> "EEHOffline.dll").
    public static string FileNameOf(string gameRelative)
    {
        return gameRelative.Split('/', '\\')[^1];
    }

    // The game-relative path of a patch file named by its bare name; null for any other name.
    public static string? PatchFilePathOf(string name)
    {
        return PatchFilePaths.FirstOrDefault(path => string.Equals(FileNameOf(path), name, StringComparison.OrdinalIgnoreCase));
    }

    // A patch file as it is now (present, size, SHA-256). Present with a null hash means it is there but cannot be read (locked or denied).
    public static BackupFile DescribePatchFile(string install, string gameRelative)
    {
        string path = WritablePath(install, gameRelative);
        bool present = FileSystemConnection.Exists(path);
        return new BackupFile(FileNameOf(gameRelative), present, present ? FileSystemConnection.SizeOf(path) : null, present ? FileSystemConnection.Sha256OfFile(path) : null);
    }

    // The journal's name for the temporary file a write of this patch file uses: "<path>.eeh-writing".
    public static string TemporaryPathOf(string gameRelative)
    {
        return WritableName(gameRelative) + TemporarySuffix;
    }

    // Writes one patch file: copies sourcePath (read only; it may be the .orig) to <target>.eeh-writing next to the target, flushes it to disk, then
    // moves it over the target, so a failure never leaves half a DLL. ArgumentException for any target but the two patch files, or a source that is the
    // target; false (temporary file removed, one log line) when Windows refuses.
    public static bool ReplacePatchFile(string install, string gameRelative, string sourcePath)
    {
        string target = WritablePath(install, gameRelative);
        string temporary = target + TemporarySuffix;
        if (string.Equals(Path.GetFullPath(sourcePath), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"The source of {gameRelative} is the file itself.");
        }
        try
        {
            using (var source = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var written = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                source.CopyTo(written);
                written.Flush(flushToDisk: true);
            }
            File.Move(temporary, target, overwrite: true);
            DataFolderConnection.AppendLogLine($"GameFolderConnection.ReplacePatchFile: wrote {target} from {sourcePath}");
            return true;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"GameFolderConnection.ReplacePatchFile: could not write {target} from {sourcePath}: {problem.Message}");
            DeleteQuietly(temporary);
            return false;
        }
    }

    // Removes one patch file (only after a backup that holds it; the action makes sure). True when it is gone (or was not there).
    public static bool RemovePatchFile(string install, string gameRelative)
    {
        string target = WritablePath(install, gameRelative);
        try
        {
            File.Delete(target);
            DataFolderConnection.AppendLogLine($"GameFolderConnection.RemovePatchFile: removed {target}");
            return !File.Exists(target);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"GameFolderConnection.RemovePatchFile: could not remove {target}: {problem.Message}");
            return false;
        }
    }

    // Deletes the .eeh-writing files an interrupted write of the two patch files may have left; returns how many were there.
    public static int RemoveTemporaryFiles(string install)
    {
        int removed = 0;
        foreach (string temporary in PatchFilePaths.Select(path => WritablePath(install, path) + TemporarySuffix).Where(File.Exists))
        {
            removed += DeleteQuietly(temporary) ? 1 : 0;
        }
        return removed;
    }

    private static bool DeleteQuietly(string path)
    {
        try
        {
            File.Delete(path);
            DataFolderConnection.AppendLogLine($"GameFolderConnection: removed the temporary file {path}");
            return true;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"GameFolderConnection: could not remove the temporary file {path}: {problem.Message}");
            return false;
        }
    }

    // The one gate for the patch's writes (mod bytes have their own, launcher/Core/Connections/ModGameFileConnection.cs): the real path of one of the two patch files; ArgumentException for anything else (Assembly-CSharp.dll.orig above all).
    private static string WritablePath(string install, string gameRelative)
    {
        return LocalPath(install, WritableName(gameRelative));
    }

    private static string WritableName(string gameRelative)
    {
        string normal = gameRelative.Replace('\\', '/');
        if (!PatchFilePaths.Contains(normal, StringComparer.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"The launcher writes only the patch files, never {gameRelative}.");
        }
        return normal;
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/InstallActions.cs, launcher/Core/Actions/PatchActions.cs, launcher/Core/Actions/PatchWriteActions.cs,
    //  launcher/Core/Actions/BackupActions.cs and launcher/Core/Actions/ToolsActions.cs, and by launcher/Core/Connections/GameBackupConnection.cs)
}
