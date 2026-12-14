// FILE: launcher/Core/Connections/ReshadeConnection.cs
// WHAT: The ReShade files of a game folder (BUILD_PROMPT 5.5; restoration/tools/eeh/game.py set_reshade): whether <install>\d3d9.dll and <install>\d3d9.dll.eeh-disabled exist, their hash, a one-time copy of the DLL into <data folder>\backups\reshade\<SHA-256>.dll (through .writing and a move, hashed again, never read-only; a .writing left by a killed copy is swept first), and the rename between the two names that never overwrites. The two file names live only here (callers say which one with a bool: true is d3d9.dll, the enabled name). The caller (an action) holds the install's lock and has checked that the game is not running. Since 2026-12-13 (the optional add-on) also the DLL's own version (its version resource, read only) and the files under reshade-shaders\ (read only, links not followed), for the status and the adoption backup.
// ROLE: Connections
// TALKS TO: launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs
// EDIT HERE: the file and folder names are the constants in SETUP (keep them equal to game.py's).

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Diagnostics;
using System.IO;

namespace EEH.Core.Connections;

public static class ReshadeConnection
{
    private const string EnabledFileName = "d3d9.dll";
    private const string DisabledFileName = "d3d9.dll.eeh-disabled";
    private const string BackupsFolderName = "backups";
    private const string ReshadeFolderName = "reshade";
    private const string CopyExtension = ".dll";
    private const string WritingPattern = "*.writing";
    private const string WritingSuffix = ".writing";
    private const string ShadersFolderName = "reshade-shaders";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static string BackupFolder => Path.Combine(DataFolderConnection.Root, BackupsFolderName, ReshadeFolderName);

    // The bare file name: d3d9.dll (enabled true) or d3d9.dll.eeh-disabled (false); for sentences and the log.
    public static string NameOf(bool enabled) => enabled ? EnabledFileName : DisabledFileName;

    // Whether d3d9.dll and d3d9.dll.eeh-disabled exist in the install folder.
    public static (bool Enabled, bool Disabled) Files(string installFolder)
    {
        return (File.Exists(Path.Combine(installFolder, EnabledFileName)), File.Exists(Path.Combine(installFolder, DisabledFileName)));
    }

    // The SHA-256 of one of the two files, or null when it is missing or unreadable.
    public static string? Sha256Of(string installFolder, bool enabled)
    {
        return FileSystemConnection.Sha256OfFile(Path.Combine(installFolder, NameOf(enabled)));
    }

    // Keeps one copy of the file (enabled: d3d9.dll, else d3d9.dll.eeh-disabled) as backups\reshade\<SHA-256>.dll (written once per distinct DLL,
    // re-hashed); sha256 is the file's hash. False when the file cannot be read or the copy is not right.
    public static bool KeepCopy(string installFolder, bool enabled, out string? sha256)
    {
        string source = Path.Combine(installFolder, NameOf(enabled));
        sha256 = FileSystemConnection.Sha256OfFile(source);
        if (sha256 is null)
        {
            DataFolderConnection.AppendLogLine($"ReshadeConnection.KeepCopy: {source} cannot be read");
            return false;
        }
        SweepWriting();
        string target = Path.Combine(BackupFolder, sha256 + CopyExtension);
        bool kept = string.Equals(FileSystemConnection.Sha256OfFile(target), sha256, StringComparison.OrdinalIgnoreCase) || WriteCopy(source, target, sha256);
        DataFolderConnection.AppendLogLine($"ReshadeConnection.KeepCopy: {source} ({sha256}) {(kept ? "kept as" : "could NOT be kept as")} {target}");
        return kept;
    }

    // Removes the .writing files a killed copy left in backups\reshade (the next copy would overwrite them, but they must not stay behind).
    private static void SweepWriting()
    {
        if (!Directory.Exists(BackupFolder))
        {
            return;
        }
        foreach (string left in Directory.EnumerateFiles(BackupFolder, WritingPattern))
        {
            bool removed = FileSystemConnection.DeleteQuietly(left);
            DataFolderConnection.AppendLogLine($"ReshadeConnection.SweepWriting: {left} {(removed ? "removed" : "could not be removed")}");
        }
    }

    // The copy through .writing: hashed, made writable (a read-only d3d9.dll must not give a read-only kept copy), moved, hashed again.
    private static bool WriteCopy(string source, string target, string sha256)
    {
        string writing = target + WritingSuffix;
        try
        {
            Directory.CreateDirectory(BackupFolder);
            File.Copy(source, writing, overwrite: true);
            File.SetAttributes(writing, File.GetAttributes(writing) & ~FileAttributes.ReadOnly);
            if (!string.Equals(FileSystemConnection.Sha256OfFile(writing), sha256, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(writing);
                return false;
            }
            File.Move(writing, target, overwrite: true);
            return string.Equals(FileSystemConnection.Sha256OfFile(target), sha256, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"ReshadeConnection.KeepCopy: could not write {target}: {problem.Message}");
            FileSystemConnection.DeleteQuietly(writing);
            return false;
        }
    }

    // Renames one name to the other inside the install folder (toEnabled: d3d9.dll.eeh-disabled to d3d9.dll, else the other way), never over an
    // existing file; false (with a log line) on any failure.
    public static bool Rename(string installFolder, bool toEnabled)
    {
        string source = Path.Combine(installFolder, NameOf(!toEnabled));
        string target = Path.Combine(installFolder, NameOf(toEnabled));
        try
        {
            File.Move(source, target, overwrite: false);
            DataFolderConnection.AppendLogLine($"ReshadeConnection.Rename: {source} -> {target}");
            return true;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"ReshadeConnection.Rename: could not rename {source} -> {target}: {problem.Message}");
            return false;
        }
    }

    // The DLL's version from its version resource (enabled: d3d9.dll, else d3d9.dll.eeh-disabled): the product version's leading numbers ("6.7.3"),
    // else the file version's; null when the file is missing or has no version resource. Reads only the resource; never loads the DLL.
    public static string? VersionOf(string installFolder, bool enabled)
    {
        string path = Path.Combine(installFolder, NameOf(enabled));
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }
            FileVersionInfo information = FileVersionInfo.GetVersionInfo(path);
            string? text = LeadingNumbers(information.ProductVersion) ?? LeadingNumbers(information.FileVersion);
            return text;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException or ArgumentException)
        {
            DataFolderConnection.AppendLogLine($"ReshadeConnection.VersionOf: could not read the version of {path}: {problem.Message}");
            return null;
        }
    }

    // "6.7.3.2149" stays "6.7.3.2149", "6.9.0 (beta)" becomes "6.9.0"; null when it does not start with a digit.
    private static string? LeadingNumbers(string? version)
    {
        string text = new((version ?? string.Empty).Trim().TakeWhile(character => char.IsAsciiDigit(character) || character == '.').ToArray());
        text = text.TrimEnd('.');
        return text.Length == 0 ? null : text;
    }

    // Every file under <install>\reshade-shaders\ as a game path with forward slashes (links and junctions are not followed); empty when there is none.
    public static IReadOnlyList<string> ShaderFiles(string installFolder)
    {
        string folder = Path.Combine(installFolder, ShadersFolderName);
        try
        {
            if (!Directory.Exists(folder) || FileSystemConnection.IsLink(folder))
            {
                return [];
            }
            var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true };
            return Directory.EnumerateFiles(folder, "*", options).Select(path => Path.GetRelativePath(installFolder, path).Replace('\\', '/')).ToList();
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"ReshadeConnection.ShaderFiles: could not list {folder}: {problem.Message}");
            return [];
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/LaunchOptionsActions.cs, launcher/Core/Actions/ReshadeActions.cs and launcher/Core/Actions/ReshadeInstallActions.cs)
}
