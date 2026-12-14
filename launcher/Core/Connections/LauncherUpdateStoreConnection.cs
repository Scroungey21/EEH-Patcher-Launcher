// FILE: launcher/Core/Connections/LauncherUpdateStoreConnection.cs
// WHAT: The launcher's own update files in its data folder (2026-12-13): updates\latest.json (the newest release found), updates\checked.txt (when GitHub last answered a check, a release or not), updates\outcome.json (how the last swap ended), updates\swap.json (the journal of a swap in progress), updates\operation.lock (one download or swap at a time), the download folders updates\download-<stamp>\ (the ZIP and SHA256SUMS.txt), the staged releases updates\staging\<version>-<stamp>\ (made under a .partial name and renamed when whole) and the kept versions updates\previous\<version>-<stamp>\ (the files a swap set aside). Only folders it made itself are ever removed.
// ROLE: Connections
// TALKS TO: launcher/Core/Shapes/LauncherRelease.cs, launcher/Core/Shapes/LauncherSwapJournal.cs, launcher/Core/Shapes/LauncherUpdateOutcome.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/JsonFileConnection.cs
// EDIT HERE: the file and folder names are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.IO;
using EEH.Core.Shapes;

namespace EEH.Core.Connections;

public static class LauncherUpdateStoreConnection
{
    private const string FolderName = "updates";
    private const string LatestFileName = "latest.json";
    private const string CheckedFileName = "checked.txt";
    private const string OutcomeFileName = "outcome.json";
    private const string JournalFileName = "swap.json";
    private const string LockFileName = "operation.lock";
    private const string DownloadPrefix = "download-";
    private const string StagingFolderName = "staging";
    private const string PreviousFolderName = "previous";
    private const string PartialSuffix = ".partial";
    private const string Caller = "LauncherUpdateStoreConnection";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static string Folder => Path.Combine(DataFolderConnection.Root, FolderName);

    public static string StagingFolder => Path.Combine(Folder, StagingFolderName);

    public static string PreviousFolder => Path.Combine(Folder, PreviousFolderName);

    public static LauncherRelease? ReadLatest() => JsonFileConnection.Read<LauncherRelease>(Path.Combine(Folder, LatestFileName), Caller).Value;

    public static bool WriteLatest(LauncherRelease latest) => JsonFileConnection.WriteDurable(Path.Combine(Folder, LatestFileName), latest, keepPrevious: false, Caller + ".WriteLatest");

    // When GitHub last answered a check (even with no usable release), as round-trip text; null when never or unreadable.
    public static DateTimeOffset? ReadChecked()
    {
        string? text = FileSystemConnection.ReadSharedText(Path.Combine(Folder, CheckedFileName));
        return DateTimeOffset.TryParse(text?.Trim(), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out DateTimeOffset at) ? at : null;
    }

    public static bool WriteChecked(DateTimeOffset at)
    {
        try
        {
            FileSystemConnection.WriteTextAtomic(Path.Combine(Folder, CheckedFileName), at.ToString("o", System.Globalization.CultureInfo.InvariantCulture));
            return true;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"{Caller}.WriteChecked: {problem.Message}");
            return false;
        }
    }

    public static LauncherUpdateOutcome? ReadOutcome() => JsonFileConnection.Read<LauncherUpdateOutcome>(Path.Combine(Folder, OutcomeFileName), Caller).Value;

    public static bool WriteOutcome(LauncherUpdateOutcome outcome) => JsonFileConnection.WriteDurable(Path.Combine(Folder, OutcomeFileName), outcome, keepPrevious: true, Caller + ".WriteOutcome");

    public static bool JournalExists() => File.Exists(Path.Combine(Folder, JournalFileName));

    public static LauncherSwapJournal? ReadJournal() => JsonFileConnection.Read<LauncherSwapJournal>(Path.Combine(Folder, JournalFileName), Caller).Value;

    public static bool WriteJournal(LauncherSwapJournal journal) => JsonFileConnection.WriteDurable(Path.Combine(Folder, JournalFileName), journal, keepPrevious: false, Caller + ".WriteJournal");

    public static bool DeleteJournal()
    {
        string path = Path.Combine(Folder, JournalFileName);
        return !File.Exists(path) || FileSystemConnection.DeleteQuietly(path);
    }

    // updates\operation.lock held (deleted on close); null when another download or swap holds it.
    public static IDisposable? LockOperation() => DataFolderConnection.HoldLockFile(Path.Combine(Folder, LockFileName), Caller + ".LockOperation");

    // A fresh folder for one download (updates\download-<stamp>\), its staging folder under a .partial name, or a set-aside folder; null when it cannot be made.
    public static string? CreateDownload() => Create(Path.Combine(Folder, DownloadPrefix + DataFolderConnection.UniqueStamp()));

    public static string? CreatePartialStaging(string version) => Create(Path.Combine(StagingFolder, $"{version}-{DataFolderConnection.UniqueStamp()}{PartialSuffix}"));

    public static string? CreatePrevious(string version) => Create(Path.Combine(PreviousFolder, $"{version}-{DataFolderConnection.UniqueStamp()}"));

    private static string? Create(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            return folder;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"{Caller}.Create: could not make {folder}: {problem.Message}");
            return null;
        }
    }

    public static string FileIn(string folder, string name) => Path.Combine(folder, name);

    // A whole staging folder renamed from its .partial name to its final one; the final path, or null.
    public static string? FinishStaging(string partial)
    {
        string final = partial.EndsWith(PartialSuffix, StringComparison.Ordinal) ? partial[..^PartialSuffix.Length] : partial;
        try
        {
            Directory.Move(partial, final);
            return final;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"{Caller}.FinishStaging: could not rename {partial}: {problem.Message}");
            return null;
        }
    }

    // Every whole staged release folder (full paths, newest name last; the .partial ones left out).
    public static IReadOnlyList<string> StagedFolders() => FileSystemConnection.FolderNames(StagingFolder).Where(name => !name.EndsWith(PartialSuffix, StringComparison.Ordinal))
        .Order(StringComparer.Ordinal).Select(name => Path.Combine(StagingFolder, name)).ToList();

    // A kept version's full path from its bare name (outcome.json's previous).
    public static string PreviousPathOf(string name) => Path.Combine(PreviousFolder, Path.GetFileName(name));

    public static string NameOf(string folder) => Path.GetFileName(folder.TrimEnd('\\', '/'));

    // One folder this store made, removed with everything in it (only a download-* folder or a folder directly under staging\ or previous\, never a
    // link, never anything else); false when it stays (logged).
    public static bool Remove(string folder)
    {
        string full = Path.GetFullPath(folder).TrimEnd('\\');
        string? parent = Path.GetDirectoryName(full);
        bool mine = (Same(parent, Folder) && Path.GetFileName(full).StartsWith(DownloadPrefix, StringComparison.Ordinal)) || Same(parent, StagingFolder) || Same(parent, PreviousFolder);
        try
        {
            if (mine && Directory.Exists(full) && !FileSystemConnection.IsLink(full))
            {
                Directory.Delete(full, recursive: true);
            }
            return !Directory.Exists(full);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"{Caller}.Remove: could not remove {full}: {problem.Message}");
            return false;
        }
    }

    private static bool Same(string? first, string second) => first is not null && string.Equals(first.TrimEnd('\\'), Path.GetFullPath(second).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

    // Every download, staging and kept folder except the ones named in keep (full paths), removed; a folder in use (a running updater) stays.
    public static void Sweep(IReadOnlyCollection<string> keep)
    {
        IEnumerable<string> downloads = FileSystemConnection.FolderNames(Folder).Where(name => name.StartsWith(DownloadPrefix, StringComparison.Ordinal)).Select(name => Path.Combine(Folder, name));
        IEnumerable<string> staged = FileSystemConnection.FolderNames(StagingFolder).Select(name => Path.Combine(StagingFolder, name));
        IEnumerable<string> kept = FileSystemConnection.FolderNames(PreviousFolder).Select(name => Path.Combine(PreviousFolder, name));
        foreach (string folder in downloads.Concat(staged).Concat(kept).Where(folder => !keep.Any(item => Same(item, folder))))
        {
            Remove(folder);
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by the launcher update actions: launcher/Core/Actions/LauncherUpdateActions.cs, LauncherDownloadActions.cs and LauncherApplyActions.cs)
}
