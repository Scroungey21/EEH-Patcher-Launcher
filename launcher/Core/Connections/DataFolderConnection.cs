// FILE: launcher/Core/Connections/DataFolderConnection.cs
// WHAT: The launcher data folder %LOCALAPPDATA%\EEHRestoration\ (BUILD_PROMPT 7.6): reads files from its art\ folder, locks, makes, sweeps and swaps in the art staging folders of extract-art (keeping art.previous), reads and writes settings.json, and appends lines to launcher.log (kept to one previous file).
// ROLE: Connections
// TALKS TO: launcher/Core/Shapes/LauncherSettings.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/GameFolderConnection.cs
// EDIT HERE: the folder and file names and the log size limit are the constants in SETUP; this is the only file that knows where the data folder is.
//            The EEH_DATA_FOLDER environment variable, read once, moves the whole folder (the test project points it at a temporary folder), unless it lies in a game install (ChooseRoot).

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using EEH.Core.Shapes;

namespace EEH.Core.Connections;

public static class DataFolderConnection
{
    private const string FolderName = "EEHRestoration";
    private const string ArtFolderName = "art";
    private const string LogFileName = "launcher.log";
    private const string PreviousLogFileName = "launcher.previous.log";
    private const long LogLimitBytes = 5 * 1024 * 1024;
    private const string SettingsFileName = "settings.json";
    private const string OverrideVariable = "EEH_DATA_FOLDER";
    private const string StagingMarker = ".staging-";
    private const string PreviousSuffix = ".previous";
    private const string LockSuffix = ".lock";
    private static readonly JsonSerializerOptions SettingsFormat = new() { WriteIndented = true };

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static string Root { get; } = ChooseRoot(Environment.GetEnvironmentVariable(OverrideVariable), StandardRoot);

    public static string StandardRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), FolderName);

    public static string ArtFolder => Path.Combine(Root, ArtFolderName);

    public static string LogFile => Path.Combine(Root, LogFileName);

    // The data folder: standard, or the requested one (EEH_DATA_FOLDER) unless that folder or a folder above it is a game install (epic.exe and epic_Data,
    // links resolved): then standard, with one line in standard's launcher.log. It runs before Root exists, so it never logs through AppendLogLine.
    public static string ChooseRoot(string? requested, string standard)
    {
        if (string.IsNullOrWhiteSpace(requested))
        {
            return standard;
        }
        string full = Path.GetFullPath(requested);
        string? install = InstallAbove(full) ?? InstallAbove(FileSystemConnection.FinalPath(full));
        if (install is null)
        {
            return full;
        }
        WriteLogLine(standard, $"DataFolderConnection.Root: {OverrideVariable} names {full}, which lies in the game install {install}; using {standard} instead, because the launcher never writes in the game folder");
        return standard;
    }

    private static string? InstallAbove(string folder)
    {
        for (string? current = folder; current is not null; current = Path.GetDirectoryName(current))
        {
            if (GameFolderConnection.IsInstall(current))
            {
                return current;
            }
        }
        return null;
    }

    // Reads one art file whole, so no file stays open; null when the file is missing or unreadable (the caller degrades).
    public static byte[]? ReadArtFile(string fileName)
    {
        string path = Path.Combine(ArtFolder, fileName);
        if (!File.Exists(path))
        {
            AppendLogLine($"DataFolderConnection.ReadArtFile: {path} is missing");
            return null;
        }
        try
        {
            byte[] bytes = File.ReadAllBytes(path);
            AppendLogLine($"DataFolderConnection.ReadArtFile: read {path} ({bytes.Length} bytes)");
            return bytes;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            AppendLogLine($"DataFolderConnection.ReadArtFile: could not read {path}: {problem.Message}");
            return null;
        }
    }

    // settings.json; a missing or unreadable file gives the empty settings, never an error.
    public static LauncherSettings ReadSettings()
    {
        string path = Path.Combine(Root, SettingsFileName);
        string? text = FileSystemConnection.ReadSharedText(path);
        try
        {
            LauncherSettings? settings = text is null ? null : JsonSerializer.Deserialize<LauncherSettings>(text);
            AppendLogLine($"DataFolderConnection.ReadSettings: {(settings is null ? "no settings" : "read")} {path}");
            return settings ?? new LauncherSettings();
        }
        catch (JsonException problem)
        {
            AppendLogLine($"DataFolderConnection.ReadSettings: could not read {path}: {problem.Message}");
            return new LauncherSettings();
        }
    }

    // Writes settings.json.writing first, then moves it over settings.json, so a crash never leaves half a file. False when it could not be written.
    public static bool WriteSettings(LauncherSettings settings)
    {
        string path = Path.Combine(Root, SettingsFileName);
        try
        {
            FileSystemConnection.WriteTextAtomic(path, JsonSerializer.Serialize(settings, SettingsFormat));
            AppendLogLine($"DataFolderConnection.WriteSettings: wrote {path}");
            return true;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            AppendLogLine($"DataFolderConnection.WriteSettings: could not write {path}: {problem.Message}");
            return false;
        }
    }

    // An exclusive "<artFolder>.lock" next to the art folder, held for one whole extract-and-swap and deleted when disposed; null when another
    // extract-art holds it (or it cannot be made). Two runs on the same art folder therefore never share a staging folder or swap at once.
    public static IDisposable? LockArtFolder(string artFolder) => HoldLockFile(artFolder + LockSuffix, "DataFolderConnection.LockArtFolder");

    // One exclusive lock file (its folder created first), held until disposed and deleted then (FileOptions.DeleteOnClose); null when another holder has it
    // or it cannot be made. caller names the log lines. Used by the art lock and the Android import lock; the Phase 2 and 3 locks keep their own copies.
    public static IDisposable? HoldLockFile(string path, string caller)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var held = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            AppendLogLine($"{caller}: holding {path}");
            return held;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            AppendLogLine($"{caller}: could not hold {path}: {problem.Message}");
            return null;
        }
    }

    // "<yyyyMMdd-HHmmss>-<8 hex>": the local time and a random id, the suffix of the work folders the launcher makes (art staging, Android import folders).
    public static string UniqueStamp() => $"{DateTimeOffset.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..8]}";

    // A new empty sibling "<artFolder>.staging-<yyyyMMdd-HHmmss>-<8 hex>" for extract-art to write into; null when it cannot be created or already exists.
    public static string? CreateArtStaging(string artFolder)
    {
        string staging = $"{artFolder}{StagingMarker}{UniqueStamp()}";
        try
        {
            if (Directory.Exists(staging))
            {
                AppendLogLine($"DataFolderConnection.CreateArtStaging: {staging} already exists");
                return null;
            }
            Directory.CreateDirectory(staging);
            AppendLogLine($"DataFolderConnection.CreateArtStaging: created {staging}");
            return staging;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            AppendLogLine($"DataFolderConnection.CreateArtStaging: could not create {staging}: {problem.Message}");
            return null;
        }
    }

    // Removes the "<artFolder>.staging-*" siblings last written more than olderThan ago (left by a run that was killed), through RemoveStaging's marker check.
    public static void RemoveStaleStaging(string artFolder, TimeSpan olderThan)
    {
        string? parent = Path.GetDirectoryName(artFolder);
        string prefix = Path.GetFileName(artFolder) + StagingMarker;
        DateTime limit = DateTime.UtcNow - olderThan;
        foreach (string name in parent is null ? [] : FileSystemConnection.FolderNames(parent))
        {
            string folder = Path.Combine(parent!, name);
            if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && Directory.GetLastWriteTimeUtc(folder) < limit)
            {
                RemoveStaging(folder);
            }
        }
    }

    // Where SwapArtFolder keeps the art it replaces (and which older folder of that name it deletes first).
    public static string PreviousArtFolder(string artFolder) => artFolder + PreviousSuffix;

    // Puts a checked staging folder in place of the art folder, keeping the old art as "<artFolder>.previous" (an older .previous is deleted first, but only when there is old art to take its place: with no art folder the last copy stays).
    // On any failure the art folder is left as it was (put back if it had been moved) and false is returned.
    public static bool SwapArtFolder(string staging, string artFolder, out string? previousFolder)
    {
        string previous = PreviousArtFolder(artFolder);
        previousFolder = null;
        bool hadArt = Directory.Exists(artFolder);
        if (hadArt && Directory.Exists(previous) && !TryArtFolderStep(() => Directory.Delete(previous, recursive: true), $"delete {previous}"))
        {
            return false;
        }
        if (hadArt && !TryArtFolderStep(() => Directory.Move(artFolder, previous), $"move {artFolder} to {previous}"))
        {
            return false;
        }
        if (!TryArtFolderStep(() => Directory.Move(staging, artFolder), $"move {staging} to {artFolder}"))
        {
            if (hadArt)
            {
                TryArtFolderStep(() => Directory.Move(previous, artFolder), $"put {previous} back as {artFolder}");
            }
            return false;
        }
        previousFolder = hadArt ? previous : null;
        AppendLogLine($"DataFolderConnection.SwapArtFolder: {artFolder} now holds the new art{(hadArt ? $", the old art is in {previous}" : string.Empty)}");
        return true;
    }

    private static bool TryArtFolderStep(Action step, string description)
    {
        try
        {
            step();
            return true;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            AppendLogLine($"DataFolderConnection.SwapArtFolder: could not {description}: {problem.Message}");
            return false;
        }
    }

    // Deletes a staging folder made by CreateArtStaging; refuses any folder whose name does not carry the staging marker.
    public static void RemoveStaging(string staging)
    {
        if (!Path.GetFileName(staging).Contains(StagingMarker, StringComparison.Ordinal) || !Directory.Exists(staging))
        {
            return;
        }
        try
        {
            Directory.Delete(staging, recursive: true);
            AppendLogLine($"DataFolderConnection.RemoveStaging: removed {staging}");
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            AppendLogLine($"DataFolderConnection.RemoveStaging: could not remove {staging}: {problem.Message}");
        }
    }

    // One plain line to launcher.log and to the debug output (BUILD_PROMPT 9 Logging).
    public static void AppendLogLine(string text)
    {
        WriteLogLine(Root, text);
    }

    // When launcher.log has passed LogLimitBytes it becomes launcher.previous.log (replacing the older one) and a new launcher.log starts.
    private static void WriteLogLine(string root, string text)
    {
        string line = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz} {text}";
        Debug.WriteLine(line);
        string log = Path.Combine(root, LogFileName);
        try
        {
            Directory.CreateDirectory(root);
            if (new FileInfo(log) is { Exists: true, Length: > LogLimitBytes })
            {
                File.Move(log, Path.Combine(root, PreviousLogFileName), overwrite: true);
            }
            File.AppendAllText(log, line + Environment.NewLine);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine($"DataFolderConnection.AppendLogLine: could not write {LogFileName}: {problem.Message}");
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by the actions in launcher/Core/Actions/ and by the other connections for their log lines)
}
