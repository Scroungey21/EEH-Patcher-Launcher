// FILE: launcher/Core/Rules/BackupRules.cs
// WHAT: Pure decisions about game-file backups (BUILD_PROMPT 5.2 Roll back, 7.6): a new backup id, the time an id stands for (launcher yyyyMMdd_HHmmss[_n] and deploy live_yyyyMMdd_HHmmss), which ids are valid, the newest-first order, finding a backup by id, whether a backup record is complete, whether a launcher backup still matches its record and belongs to this install, whether a deploy backup's file is the assembly it is named for, and which files a write changes.
// ROLE: Rules
// TALKS TO: launcher/Core/Rules/HashRules.cs, launcher/Core/Shapes/BackupEntry.cs, launcher/Core/Shapes/BackupFile.cs, launcher/Core/Shapes/BackupManifest.cs, launcher/Core/Shapes/FileChange.cs
// EDIT HERE: the two id forms are LauncherIdPattern and DeployIdPattern in SETUP (strict: no separators, no dots, so an id is never a path).

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using System.Text.RegularExpressions;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class BackupRules
{
    private const string StampFormat = "yyyyMMdd_HHmmss";
    private static readonly Regex LauncherIdPattern = new(@"^(?<stamp>\d{8}_\d{6})(_(?<number>[2-9]|[1-9]\d{1,3}))?$");
    private static readonly Regex DeployIdPattern = new(@"^live_(?<stamp>\d{8}_\d{6})$");
    private static readonly char[] Separators = ['\\', '/'];

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The local time yyyyMMdd_HHmmss of now (passed in), with _2, _3 ... when an existing backup (or a .writing folder) already has that name.
    public static string NewId(IEnumerable<string> existingIds, DateTime localNow)
    {
        var taken = new HashSet<string>(existingIds, StringComparer.OrdinalIgnoreCase);
        string stamp = localNow.ToString(StampFormat, CultureInfo.InvariantCulture);
        if (!taken.Contains(stamp))
        {
            return stamp;
        }
        int number = 2;
        while (taken.Contains($"{stamp}_{number}"))
        {
            number++;
        }
        return $"{stamp}_{number}";
    }

    public static bool IsLauncherId(string? id) => id is not null && LauncherIdPattern.IsMatch(id) && CreatedOf(id) is not null;

    public static bool IsDeployId(string? id) => id is not null && DeployIdPattern.IsMatch(id) && CreatedOf(id) is not null;

    // The local time an id names (both forms); null for anything else, including path-like text such as "..\x" or "a/b".
    public static DateTime? CreatedOf(string? id)
    {
        if (id is null || id.IndexOfAny(Separators) >= 0)
        {
            return null;
        }
        Match match = LauncherIdPattern.Match(id);
        match = match.Success ? match : DeployIdPattern.Match(id);
        return match.Success && DateTime.TryParseExact(match.Groups["stamp"].Value, StampFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime created)
            ? created
            : null;
    }

    // Newest first by the time in the id; in the same second the higher _n first (numbers compare as numbers, so _10 is newer than _9), then by id.
    public static IReadOnlyList<BackupEntry> NewestFirst(IEnumerable<BackupEntry> entries)
    {
        return entries
            .OrderByDescending(entry => entry.Created)
            .ThenByDescending(entry => SequenceOf(entry.Id))
            .ThenByDescending(entry => entry.Id, StringComparer.Ordinal)
            .ToList();
    }

    private static int SequenceOf(string id)
    {
        Match match = LauncherIdPattern.Match(id);
        return match.Success && match.Groups["number"].Success ? int.Parse(match.Groups["number"].Value, CultureInfo.InvariantCulture) : 1;
    }

    // The entry with exactly this id (ordinal); null for an id of neither form (so a path never matches) or one that is not in the list.
    public static BackupEntry? Find(string? id, IReadOnlyList<BackupEntry> entries)
    {
        if (!IsLauncherId(id) && !IsDeployId(id))
        {
            return null;
        }
        return entries.FirstOrDefault(entry => string.Equals(entry.Id, id, StringComparison.Ordinal));
    }

    // True when two full folder paths name the same folder (case and trailing separators ignored). Callers pass paths with links resolved.
    public static bool SameFolder(string first, string second)
    {
        string left = first.Replace(Separators[1], Separators[0]).TrimEnd(Separators);
        string right = second.Replace(Separators[1], Separators[0]).TrimEnd(Separators);
        return string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
    }

    // Null when a launcher backup can be rolled back to: its record names this folder's id and this install (both paths resolved by the caller), and
    // every file it records is still there with the recorded hash (or still absent). Otherwise the first problem in plain words.
    public static string? ManifestProblem(BackupManifest manifest, string folderId, string manifestInstallFinal, string installFinal, IReadOnlyList<BackupFile> actual)
    {
        if (!string.Equals(manifest.Id, folderId, StringComparison.Ordinal))
        {
            return $"The record of backup {folderId} names another backup ({manifest.Id}).";
        }
        if (!SameFolder(manifestInstallFinal, installFinal))
        {
            return $"Backup {folderId} belongs to another install ({manifest.InstallFolder}).";
        }
        if (manifest.Files.Count == 0)
        {
            return $"The record of backup {folderId} lists no files.";
        }
        foreach (BackupFile recorded in manifest.Files)
        {
            BackupFile? found = actual.FirstOrDefault(file => string.Equals(file.Name, recorded.Name, StringComparison.OrdinalIgnoreCase));
            bool matches = found is not null && found.Present == recorded.Present && (!recorded.Present || HashRules.Same(found.Sha256, recorded.Sha256));
            if (!matches)
            {
                return $"{recorded.Name} in backup {folderId} no longer matches its record.";
            }
        }
        return null;
    }

    // True when a backup.json read as a record is complete: an id, an install folder and a file list whose names are bare file names (no folder part, not
    // "." or ".."), so a record can never point outside its backup folder. An incomplete record is treated like an unreadable one.
    public static bool IsCompleteManifest(BackupManifest? manifest)
    {
        return manifest is not null && !string.IsNullOrWhiteSpace(manifest.Id) && !string.IsNullOrWhiteSpace(manifest.InstallFolder)
            && manifest.Files is not null && manifest.Files.All(file => file is not null && IsPlainName(file.Name));
    }

    private static bool IsPlainName(string? name)
    {
        return !string.IsNullOrWhiteSpace(name) && name.IndexOfAny([.. Separators, ':']) < 0 && name != "." && name != "..";
    }

    // The .NET assembly name a patch file must carry: its file name without ".dll" (Assembly-CSharp.dll holds Assembly-CSharp, EEHOffline.dll EEHOffline).
    public static string AssemblyNameFor(string fileName)
    {
        return fileName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? fileName[..^4] : fileName;
    }

    // Null when a file of a deploy (live_*) backup may be put back: present, hashed, and the .NET assembly its name promises (assemblyName is what the file's
    // metadata says, null when it is not a readable .NET assembly, a truncated copy for example). Deploy backups have no record, so this is their only check.
    public static string? DeployFileProblem(BackupFile file, string? assemblyName, string backupId)
    {
        if (!file.Present || file.Sha256 is null)
        {
            return $"{file.Name} is missing or cannot be read in deploy backup {backupId}.";
        }
        return string.Equals(assemblyName, AssemblyNameFor(file.Name), StringComparison.Ordinal)
            ? null
            : $"{file.Name} in deploy backup {backupId} is not a readable .NET assembly named {AssemblyNameFor(file.Name)} (it may be truncated or damaged).";
    }

    // One FileChange per target file, in the target's order: before is the live hash, after the target's (null = absent). Equal hashes mean unchanged.
    public static IReadOnlyList<FileChange> FilesToWrite(IReadOnlyList<BackupFile> target, IReadOnlyList<BackupFile> live)
    {
        return target.Select(file =>
        {
            BackupFile? current = live.FirstOrDefault(entry => string.Equals(entry.Name, file.Name, StringComparison.OrdinalIgnoreCase));
            string? before = current is { Present: true } ? current.Sha256 : null;
            string? after = file.Present ? file.Sha256 : null;
            return new FileChange(file.Name, before, after);
        }).ToList();
    }

    // True when a change writes or removes its file.
    public static bool Changes(FileChange change)
    {
        return !(change.BeforeSha256 is null && change.AfterSha256 is null) && !HashRules.Same(change.BeforeSha256, change.AfterSha256);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/BackupActions.cs and launcher/Core/Actions/PatchWriteActions.cs)
}
