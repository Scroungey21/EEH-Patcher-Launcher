// FILE: launcher/Core/Connections/LauncherInstallConnection.cs
// WHAT: The launcher's own program folder and any release folder like it (2026-12-13, the launcher's own updates): the folder this program runs from, a folder's release manifest eeh-launcher-files.json, the bytes (SHA-256 and size) of the files a manifest names, whether the folder can be written (a probe file made and deleted), one file moved between folders (its folders made; a rename on one drive), one file written from another folder through a hashed temporary copy, one file deleted, emptied folders removed, the wait for a process to exit, and the start of a program outside the launcher's job object (the updater, which must outlive the launcher, and the launcher it starts again).
// ROLE: Connections
// TALKS TO: launcher/Core/Shapes/LauncherFile.cs, launcher/Core/Shapes/LauncherManifest.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/JsonFileConnection.cs
// EDIT HERE: the temporary names are the constants in SETUP (the manifest's name is LauncherManifest.FileName); which files move is decided in launcher/Core/Rules/LauncherSwapRules.cs.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using EEH.Core.Shapes;

namespace EEH.Core.Connections;

public static class LauncherInstallConnection
{
    private const string WritingSuffix = ".eeh-update";
    private const string ProbePrefix = ".eeh-write-probe-";
    private const string Caller = "LauncherInstallConnection";
    private const string LinkReason = "it is inside a link or junction, which the launcher does not follow";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The folder this program runs from (no trailing separator).
    public static string RunningFolder => Path.GetFullPath(AppContext.BaseDirectory).TrimEnd('\\');

    // A folder made absolute (no trailing separator), or null for an unusable path.
    public static string? FullFolderOf(string? folder)
    {
        try
        {
            return string.IsNullOrWhiteSpace(folder) ? null : Path.GetFullPath(folder.Trim()).TrimEnd('\\');
        }
        catch (Exception problem) when (problem is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    public static bool FolderExists(string folder) => Directory.Exists(folder);

    // The folder's eeh-launcher-files.json: (manifest, false), (null, false) when missing, (null, true) when it does not read.
    public static (LauncherManifest? Manifest, bool Unreadable) ReadManifest(string folder) => JsonFileConnection.Read<LauncherManifest>(Path.Combine(folder, LauncherManifest.FileName), Caller);

    // Each relative path's bytes now (SHA-256 and size), null when no file is there; keys case ignored.
    public static IReadOnlyDictionary<string, LauncherFile?> Readings(string folder, IEnumerable<string> paths)
    {
        var readings = new Dictionary<string, LauncherFile?>(StringComparer.OrdinalIgnoreCase);
        foreach (string path in paths.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            string full = FullOf(folder, path);
            string? sha256 = File.Exists(full) ? FileSystemConnection.Sha256OfFile(full) : null;
            readings[path] = sha256 is null ? null : new LauncherFile(path, sha256, FileSystemConnection.SizeOf(full) ?? -1);
        }
        return readings;
    }

    private static string FullOf(string folder, string path) => Path.Combine(folder, path.Replace('/', Path.DirectorySeparatorChar));

    // Whether a file can be made in the folder: a probe file created and deleted again.
    public static bool IsWritable(string folder)
    {
        string probe = Path.Combine(folder, ProbePrefix + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose))
            {
            }
            return true;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"{Caller}.IsWritable: {folder} cannot be written: {problem.Message}");
            return false;
        }
    }

    // One file moved from one folder to another under the same relative path (its folders made, whatever is at the target replaced); null, or the reason.
    public static string? Move(string fromFolder, string toFolder, string path)
    {
        string target = FullOf(toFolder, path);
        try
        {
            string? linked = LinkProblem(fromFolder, path) ?? LinkProblem(toFolder, path);
            if (linked is not null)
            {
                return linked;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Move(FullOf(fromFolder, path), target, overwrite: true);
            return null;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            return ReasonOf(path, problem);
        }
    }

    // One file written from another folder: staged as <target>.eeh-update (Stage), then moved into place (nothing must be there). The written file's
    // reading, or the reason (no temporary file stays).
    public static (LauncherFile? Written, string? Problem) Write(string fromFolder, string toFolder, string path)
    {
        (LauncherFile? staged, string? problem) = Stage(fromFolder, toFolder, path);
        string target = FullOf(toFolder, path);
        try
        {
            if (staged is not null)
            {
                File.Move(target + WritingSuffix, target, overwrite: false);
            }
            return (staged, problem);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            FileSystemConnection.DeleteQuietly(target + WritingSuffix);
            return (null, ReasonOf(path, failure));
        }
    }

    // One file streamed from another folder into <target>.eeh-update beside its target, with its SHA-256 (fix stage, 2026-12-13: a swap stages every
    // new file before it replaces any). The staged file's reading, or the reason (no temporary file stays).
    public static (LauncherFile? Staged, string? Problem) Stage(string fromFolder, string toFolder, string path)
    {
        string writing = FullOf(toFolder, path) + WritingSuffix;
        try
        {
            string? linked = LinkProblem(fromFolder, path) ?? LinkProblem(toFolder, path);
            if (linked is not null)
            {
                return (null, linked);
            }
            Directory.CreateDirectory(Path.GetDirectoryName(writing)!);
            (string? sha256, long size, string? problem) = FileSystemConnection.WriteHashedFrom(FullOf(fromFolder, path), writing);
            return sha256 is null ? (null, $"{path}: {problem}") : (new LauncherFile(path, sha256, size), null);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            FileSystemConnection.DeleteQuietly(writing);
            return (null, ReasonOf(path, problem));
        }
    }

    // A staged <target>.eeh-update renamed over its target (one rename on the target's own drive, so the target is never missing); null, or the reason.
    public static string? Commit(string folder, string path)
    {
        string target = FullOf(folder, path);
        try
        {
            string? linked = LinkProblem(folder, path);
            if (linked is null)
            {
                File.Move(target + WritingSuffix, target, overwrite: true);
            }
            return linked;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            return ReasonOf(path, problem);
        }
    }

    // A staged <target>.eeh-update a failed or interrupted swap left, deleted when it is there.
    public static void RemoveStaged(string folder, string path) => FileSystemConnection.DeleteQuietly(FullOf(folder, path) + WritingSuffix);

    // One file deleted (nothing there counts as done); null, or the reason.
    public static string? Delete(string folder, string path)
    {
        string full = FullOf(folder, path);
        try
        {
            string? linked = LinkProblem(folder, path);
            if (linked is null)
            {
                File.Delete(full);
            }
            return linked;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            return ReasonOf(path, problem);
        }
    }

    // Why a relative path inside a folder may not be touched (fix stage, 2026-12-13): a part of the path below the folder is a link (a junction, a
    // symbolic link), which the swap never follows; or null. The folder itself may be reached through a link (the user's own layout).
    private static string? LinkProblem(string folder, string path)
    {
        string current = folder;
        bool linked = false;
        foreach (string part in path.Split('/'))
        {
            current = Path.Combine(current, part);
            linked |= FileSystemConnection.IsLink(current);
        }
        return linked ? $"{path}: {LinkReason}" : null;
    }

    // Whether this process runs as an administrator (an updater run elevated would copy from the user's own data folder into its install folder).
    public static bool IsElevated
    {
        get
        {
            if (!OperatingSystem.IsWindows())
            {
                return false;
            }
            using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
            return new System.Security.Principal.WindowsPrincipal(identity).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        }
    }

    private static string ReasonOf(string path, Exception problem) => $"{path}: {(FileSystemConnection.IsInUse(problem) ? FileSystemConnection.InUseReason : problem.Message)}";

    // The folders holding these relative paths, removed deepest first while empty (never the root folder itself, never a link).
    public static void RemoveEmptyFolders(string folder, IEnumerable<string> paths)
    {
        IEnumerable<string> parents = paths.SelectMany(ParentsOf).Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(parent => parent.Length);
        foreach (string parent in parents.Select(parent => FullOf(folder, parent)))
        {
            try
            {
                if (Directory.Exists(parent) && !FileSystemConnection.IsLink(parent) && !Directory.EnumerateFileSystemEntries(parent).Any())
                {
                    Directory.Delete(parent);
                }
            }
            catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
            {
                DataFolderConnection.AppendLogLine($"{Caller}.RemoveEmptyFolders: {parent} stays: {problem.Message}");
            }
        }
    }

    private static IEnumerable<string> ParentsOf(string path)
    {
        for (int slash = path.LastIndexOf('/'); slash > 0; slash = path.LastIndexOf('/', slash - 1))
        {
            yield return path[..slash];
        }
    }

    // Waits until the process with this id has exited (true at once when there is none), at most limit; false while it still runs.
    public static bool WaitForExit(int processId, TimeSpan limit)
    {
        try
        {
            using Process process = Process.GetProcessById(processId);
            bool exited = process.WaitForExit(limit);
            DataFolderConnection.AppendLogLine($"{Caller}.WaitForExit: process {processId} {(exited ? "exited" : $"still runs after {limit.TotalSeconds:0} s")}");
            return exited;
        }
        catch (Exception problem) when (problem is ArgumentException or InvalidOperationException)
        {
            return true;
        }
    }

    // Starts a program with an argument list (no shell, no window for a console program), outside the launcher's job object, so it outlives the
    // launcher; true when it started.
    public static bool Start(string program, IReadOnlyList<string> arguments, string workingFolder)
    {
        var start = new ProcessStartInfo(program) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = workingFolder };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }
        try
        {
            using Process? started = Process.Start(start);
            DataFolderConnection.AppendLogLine($"{Caller}.Start: started {program} (process {started?.Id.ToString() ?? "none"})");
            return started is not null;
        }
        catch (Exception problem) when (problem is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            DataFolderConnection.AppendLogLine($"{Caller}.Start: could not start {program}: {problem.Message}");
            return false;
        }
    }

    // The id of this program's own process.
    public static int OwnProcessId => Environment.ProcessId;

    public static string ProgramIn(string folder, string name) => Path.Combine(folder, name);

    // The full path for a relative path in a folder, its folders made (for an extraction into a fresh staging folder); null when they cannot be made.
    public static string? PrepareTarget(string folder, string path)
    {
        string target = FullOf(folder, path);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            return target;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"{Caller}.PrepareTarget: could not make the folder of {target}: {problem.Message}");
            return null;
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by the launcher update actions: launcher/Core/Actions/LauncherUpdateActions.cs, LauncherDownloadActions.cs and LauncherApplyActions.cs)
}
