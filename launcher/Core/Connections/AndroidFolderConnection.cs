// FILE: launcher/Core/Connections/AndroidFolderConnection.cs
// WHAT: The data folder's android\ folder (BUILD_PROMPT 5.1, 5.1.1, 7.6): the Phase 9a build store (android\<versionCode>\ with build.json; import.lock; the android\.importing-* folder an import fills and the android\.replaced-* folder a replace sets aside, swept when left by a crash, by the next import or by android-list when no import holds the lock; the rename into place in one move; the check that the stored files still match build.json; listing; removal that refuses links; the free space of its drive); the Phase 4 record android\apk.json is gone (build stage B), and an old one is never read or deleted. It never writes outside android\.
// ROLE: Connections
// TALKS TO: launcher/Core/Shapes/AndroidBuild.cs, launcher/Core/Shapes/AndroidBuildFile.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs
// EDIT HERE: the folder, file and marker names are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.IO;
using System.Text.Json;
using EEH.Core.Shapes;

namespace EEH.Core.Connections;

public static class AndroidFolderConnection
{
    private const string FolderName = "android";
    private const string BuildFileName = "build.json";
    private const string LockFileName = "import.lock";
    private const string ImportingMarker = ".importing-";
    private const string ReplacedMarker = ".replaced-";
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static string Folder => Path.Combine(DataFolderConnection.Root, FolderName);

    public static string BuildFolder(int versionCode) => Path.Combine(Folder, versionCode.ToString(System.Globalization.CultureInfo.InvariantCulture));

    // A file name joined to a folder this connection made (the import folder); the name is never taken from an archive entry path.
    public static string PathInside(string folder, string name) => Path.Combine(folder, name);

    // android\import.lock held exclusively (deleted when disposed) for one whole import or removal; null when another one holds it.
    public static IDisposable? LockImports() => DataFolderConnection.HoldLockFile(Path.Combine(Folder, LockFileName), "AndroidFolderConnection.LockImports");

    // android-list's sweep: when android\ exists and no import or removal holds the lock, the leftovers of a killed import are swept now (never waits;
    // never creates android\ on a data folder that has none).
    public static void SweepWhenIdle()
    {
        if (!Directory.Exists(Folder))
        {
            return;
        }
        using IDisposable? held = LockImports();
        if (held is not null)
        {
            SweepLeftovers();
        }
    }

    // Under the lock: deletes every android\.importing-* folder (an import that was killed), and for every android\.replaced-* folder either moves it
    // back (its version folder is missing: a crash between replace's two moves) or deletes it.
    public static void SweepLeftovers()
    {
        foreach (string name in FileSystemConnection.FolderNames(Folder))
        {
            string folder = Path.Combine(Folder, name);
            if (name.StartsWith(ImportingMarker, StringComparison.Ordinal))
            {
                DeleteFolder(folder, "SweepLeftovers");
            }
            else if (name.StartsWith(ReplacedMarker, StringComparison.Ordinal))
            {
                PutBackOrDelete(folder);
            }
        }
    }

    private static void PutBackOrDelete(string replaced)
    {
        AndroidBuild? build = ReadBuild(replaced, out _);
        string? target = build is null ? null : BuildFolder(build.VersionCode);
        if (target is not null && !Directory.Exists(target) && TryStep(() => Directory.Move(replaced, target), $"put {replaced} back as {target}"))
        {
            DataFolderConnection.AppendLogLine($"AndroidFolderConnection.SweepLeftovers: put {replaced} back as {target}");
            return;
        }
        DeleteFolder(replaced, "SweepLeftovers");
    }

    // A new empty android\.importing-<yyyyMMdd-HHmmss>-<8 hex>\ for one import; null when it cannot be created.
    public static string? CreateImportFolder()
    {
        string folder = Path.Combine(Folder, ImportingMarker + Stamp());
        try
        {
            Directory.CreateDirectory(Folder);
            Directory.CreateDirectory(folder);
            DataFolderConnection.AppendLogLine($"AndroidFolderConnection.CreateImportFolder: created {folder}");
            return folder;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"AndroidFolderConnection.CreateImportFolder: could not create {folder}: {problem.Message}");
            return null;
        }
    }

    // Deletes an import folder made by CreateImportFolder (refuses any other folder); nothing happens when it is already gone.
    public static void RemoveImportFolder(string folder)
    {
        if (Path.GetFileName(folder).StartsWith(ImportingMarker, StringComparison.Ordinal) && Directory.Exists(folder))
        {
            DeleteFolder(folder, "RemoveImportFolder");
        }
    }

    // Free bytes on the data folder's drive; null when Windows cannot say.
    public static long? FreeBytes()
    {
        try
        {
            return new DriveInfo(DriveName).AvailableFreeSpace;
        }
        catch (Exception problem) when (problem is IOException or ArgumentException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"AndroidFolderConnection.FreeBytes: could not read the free space of {DriveName}: {problem.Message}");
            return null;
        }
    }

    // The root of the data folder's drive ("C:\").
    public static string DriveName => Path.GetPathRoot(Path.GetFullPath(DataFolderConnection.Root)) ?? DataFolderConnection.Root;

    // Renames one file inside a folder (temporary name to stored name); false when it could not be renamed.
    public static bool RenameInside(string folder, string from, string to)
    {
        return TryStep(() => File.Move(Path.Combine(folder, from), Path.Combine(folder, to)), $"rename {from} to {to} in {folder}");
    }

    // The build.json of a build folder; null when missing. unreadable is true when the folder exists but build.json is missing or cannot be read.
    public static AndroidBuild? ReadBuild(string folder, out bool unreadable)
    {
        string path = Path.Combine(folder, BuildFileName);
        unreadable = Directory.Exists(folder);
        string? text = FileSystemConnection.ReadSharedText(path);
        try
        {
            AndroidBuild? build = text is null ? null : JsonSerializer.Deserialize<AndroidBuild>(text);
            unreadable = unreadable && build is null;
            return build;
        }
        catch (Exception problem) when (problem is JsonException or NotSupportedException)
        {
            DataFolderConnection.AppendLogLine($"AndroidFolderConnection.ReadBuild: could not read {path}: {problem.Message}");
            return null;
        }
    }

    // Writes <folder>\build.json indented through the one atomic text write; false when it could not be written.
    public static bool WriteBuild(string folder, AndroidBuild build)
    {
        string path = Path.Combine(folder, BuildFileName);
        try
        {
            FileSystemConnection.WriteTextAtomic(path, JsonSerializer.Serialize(build, Indented));
            DataFolderConnection.AppendLogLine($"AndroidFolderConnection.WriteBuild: wrote {path} ({build.Files.Count} files)");
            return true;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"AndroidFolderConnection.WriteBuild: could not write {path}: {problem.Message}");
            return false;
        }
    }

    // Moves the filled import folder to android\<versionCode>\ in one rename; the target must not exist. False when it could not be moved.
    public static bool MoveIntoPlace(string importFolder, int versionCode)
    {
        string target = BuildFolder(versionCode);
        return !Directory.Exists(target) && TryStep(() => Directory.Move(importFolder, target), $"move {importFolder} to {target}");
    }

    // Sets android\<versionCode>\ aside as android\.replaced-<stamp>-<id>\, moves the import folder in, then deletes the old one; on a failure the old
    // one is moved back. False when the new build is not in place.
    public static bool ReplaceInPlace(string importFolder, int versionCode)
    {
        string target = BuildFolder(versionCode);
        string aside = Path.Combine(Folder, ReplacedMarker + Stamp());
        if (Directory.Exists(target) && !TryStep(() => Directory.Move(target, aside), $"set {target} aside as {aside}"))
        {
            return false;
        }
        if (!TryStep(() => Directory.Move(importFolder, target), $"move {importFolder} to {target}"))
        {
            TryStep(() => Directory.Move(aside, target), $"put {aside} back as {target}");
            return false;
        }
        if (Directory.Exists(aside))
        {
            DeleteFolder(aside, "ReplaceInPlace");
        }
        return true;
    }

    // Every android\<digits>\ folder with its build (null when its build.json cannot be read); dot folders, import.lock and apk.json are not folders of builds.
    public static IReadOnlyList<(string Folder, string Name, AndroidBuild? Build)> ListBuilds()
    {
        return FileSystemConnection.FolderNames(Folder)
            .Where(name => name.Length > 0 && name.All(char.IsAsciiDigit))
            .Select(name => (Path.Combine(Folder, name), name, ReadBuild(Path.Combine(Folder, name), out _)))
            .ToList();
    }

    // Deletes android\<versionCode>\ only; refused (HasLink) when that folder or anything in it is a junction or link. Found is false when there is no such folder.
    public static (bool Found, bool Removed, bool HasLink) RemoveBuild(int versionCode)
    {
        string folder = BuildFolder(versionCode);
        if (!Directory.Exists(folder))
        {
            return (false, false, false);
        }
        if (HoldsLink(new DirectoryInfo(folder)))
        {
            DataFolderConnection.AppendLogLine($"AndroidFolderConnection.RemoveBuild: refused {folder}: it is or holds a junction or link");
            return (true, false, true);
        }
        bool removed = TryStep(() => Directory.Delete(folder, recursive: true), $"delete {folder}");
        DataFolderConnection.AppendLogLine($"AndroidFolderConnection.RemoveBuild: {(removed ? "deleted" : "could not delete")} {folder}");
        return (true, removed, false);
    }

    // True when the folder or anything below it is a reparse point; never walks into one.
    private static bool HoldsLink(DirectoryInfo folder)
    {
        if (folder.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            return true;
        }
        foreach (FileSystemInfo item in folder.EnumerateFileSystemInfos())
        {
            if (item.Attributes.HasFlag(FileAttributes.ReparsePoint) || (item is DirectoryInfo child && HoldsLink(child)))
            {
                return true;
            }
        }
        return false;
    }

    private static string Stamp() => DataFolderConnection.UniqueStamp();

    // True when every file build.json lists is in the build folder with the recorded size and SHA-256 (case ignored); a missing or changed file makes the
    // store damaged, so the same files imported again repair it instead of returning unchanged.
    public static bool StoredFilesMatch(string folder, AndroidBuild build)
    {
        foreach (AndroidBuildFile file in build.Files)
        {
            string path = Path.Combine(folder, file.Name);
            if (FileSystemConnection.SizeOf(path) != file.Size || !string.Equals(FileSystemConnection.Sha256OfFile(path), file.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                DataFolderConnection.AppendLogLine($"AndroidFolderConnection.StoredFilesMatch: {path} is missing or differs from build.json");
                return false;
            }
        }
        return true;
    }

    private static void DeleteFolder(string folder, string caller)
    {
        if (TryStep(() => Directory.Delete(folder, recursive: true), $"delete {folder}"))
        {
            DataFolderConnection.AppendLogLine($"AndroidFolderConnection.{caller}: deleted {folder}");
        }
    }

    private static bool TryStep(Action step, string description)
    {
        try
        {
            step();
            return true;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"AndroidFolderConnection: could not {description}: {problem.Message}");
            return false;
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/AndroidActions.cs and launcher/Core/Actions/AndroidStoreActions.cs)
}
