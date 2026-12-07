// FILE: launcher/Core/Rules/SaveBackupRules.cs
// WHAT: Pure decisions about save backups (BUILD_PROMPT 5.3, 5.9, 6.2; launcher/ARCHITECTURE.md section 7): a new id (above every id of its second), how many are kept, which ones pruning removes and which it must keep, what a profile's save is copied from, whether a backup folder still matches its backup.json and comes from the save location in use, the "<profile id>/<id>" name of a deleted profile's backup, the newest-first orders, and the list rows of a backup and of a deleted profile.
// ROLE: Rules
// TALKS TO: launcher/Core/Rules/BackupRules.cs, launcher/Core/Rules/HashRules.cs, launcher/Core/Rules/ProfileRules.cs, launcher/Core/Rules/SaveLocationRules.cs, launcher/Core/Shapes/DeletedProfileEntry.cs, launcher/Core/Shapes/SaveBackupEntry.cs, launcher/Core/Shapes/SaveBackupManifest.cs, launcher/Core/Shapes/SaveSource.cs, launcher/Core/Shapes/SaveFile.cs, launcher/Core/Shapes/SaveLocation.cs, launcher/Core/Shapes/SessionSentinel.cs
// EDIT HERE: the default number kept is DefaultKeep in SETUP (settings.json backupsToKeep overrides it); the sentences of ManifestProblem are its returns.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class SaveBackupRules
{
    public const int DefaultKeep = 30;
    private const char DeletedSeparator = '/';

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // backupsToKeep: null means 30, 0 or less means all.
    public static int KeepCount(int? setting)
    {
        return setting is null ? DefaultKeep : setting <= 0 ? int.MaxValue : setting.Value;
    }

    // The ids beyond the limit, oldest last in the input (newest first), never one of protectedIds (the backup just written, the one a pending sentinel
    // names, the one being restored from). Damaged backups count like the others.
    public static IReadOnlyList<string> ToPrune(IReadOnlyList<string> idsNewestFirst, int? setting, IReadOnlyCollection<string> protectedIds)
    {
        int keep = KeepCount(setting);
        return idsNewestFirst.Skip(keep).Where(id => !protectedIds.Contains(id, StringComparer.OrdinalIgnoreCase)).ToList();
    }

    // The ids pruning of profileId must keep: the ones passed in, plus the backup a left sentinel names when it belongs to that profile.
    public static IReadOnlyList<string> ProtectedIds(string profileId, IEnumerable<string> keptIds, SessionSentinel? sentinel)
    {
        bool named = sentinel?.ProfileId == profileId && sentinel.BackupId is not null;
        return keptIds.Concat(named ? [sentinel!.BackupId!] : []).ToList();
    }

    // What a profile's save is copied from: the live save when it is the active profile, its stored slot when it has one, else a first launch.
    public static SaveSource CopySourceOf(bool active, bool hasSlot)
    {
        return active ? SaveSource.Live : hasSlot ? SaveSource.Folder : SaveSource.FirstLaunch;
    }

    // Why a backup folder no longer matches its backup.json, or null: it must be readable, name the folder's id (expectedId; a stored slot passes its
    // manifest's own id), list exactly the files the folder holds with their sizes and hashes, and (location given) come from that save location: the
    // same key, and the same LocalLow folder when it records one (backups written before the Phase 3 fix stage record only the key).
    public static string? ManifestProblem(SaveBackupManifest? manifest, string expectedId, IReadOnlyList<SaveFile> actual, SaveLocation? location = null)
    {
        if (manifest is null)
        {
            return "Its backup.json is missing or cannot be read.";
        }
        if (!string.Equals(manifest.Id, expectedId, StringComparison.OrdinalIgnoreCase))
        {
            return $"Its backup.json names {manifest.Id}, not {expectedId}.";
        }
        return LocationProblem(manifest, location) ?? FilesProblem(manifest.Files, actual);
    }

    private static string? LocationProblem(SaveBackupManifest manifest, SaveLocation? location)
    {
        if (location is null)
        {
            return null;
        }
        if (!SaveLocationRules.SameKey(manifest.SaveKey, location.Key))
        {
            return $"It was taken from the save key {manifest.SaveKey}, not {location.Key}.";
        }
        bool otherFolder = manifest.SaveFolder is not null && !SaveLocationRules.SameFolder(manifest.SaveFolder, location.PersistentFolder);
        return otherFolder ? $"It was taken from the save folder {manifest.SaveFolder}, not {location.PersistentFolder}." : null;
    }

    // The first difference between two file lists (same paths, sizes and hashes), or null.
    public static string? FilesProblem(IReadOnlyList<SaveFile> expected, IReadOnlyList<SaveFile> actual)
    {
        foreach (SaveFile wanted in expected)
        {
            SaveFile? found = actual.FirstOrDefault(file => string.Equals(file.Path, wanted.Path, StringComparison.OrdinalIgnoreCase));
            if (found is null)
            {
                return $"{wanted.Path} is missing.";
            }
            if (found.Size != wanted.Size || !HashRules.Same(found.Sha256, wanted.Sha256))
            {
                return $"{wanted.Path} no longer has the hash it was written with.";
            }
        }
        SaveFile? extra = actual.FirstOrDefault(file => !expected.Any(wanted => string.Equals(file.Path, wanted.Path, StringComparison.OrdinalIgnoreCase)));
        return extra is null ? null : $"{extra.Path} was not part of the backup.";
    }

    // The files of a save layout without the given top-level names (backup.json, profile.json), for comparing a copy with its source.
    public static IReadOnlyList<SaveFile> Without(IReadOnlyList<SaveFile> files, params string[] names)
    {
        return files.Where(file => !names.Contains(file.Path, StringComparer.OrdinalIgnoreCase)).ToList();
    }

    // "<profile id>/<id>" of a deleted profile's backup; null for anything else (a path, "..", a wrong id).
    public static (string ProfileId, string Id)? ParseDeletedBackup(string? text)
    {
        string[] parts = (text ?? string.Empty).Split(DeletedSeparator);
        return parts.Length == 2 && ProfileRules.IsId(parts[0]) && BackupRules.IsLauncherId(parts[1]) ? (parts[0], parts[1]) : null;
    }

    public static string DeletedBackupName(string profileId, string id) => profileId + DeletedSeparator + id;

    // A new save backup id: the local time's stamp (BackupRules' form), numbered above every existing id of that same second, never a lower number
    // that pruning freed, so a backup made after pruning in the same second still sorts newest.
    public static string NewId(IEnumerable<string> existingIds, DateTime localNow)
    {
        string stamp = BackupRules.NewId([], localNow);
        int highest = existingIds.Where(id => BackupRules.IsLauncherId(id) && (id == stamp || id.StartsWith(stamp + "_", StringComparison.Ordinal)))
            .Select(NumberOf)
            .DefaultIfEmpty(0)
            .Max();
        return highest == 0 ? stamp : $"{stamp}_{highest + 1}";
    }

    // Newest first by the time in the id, then the higher "_n" first (as numbers), then by id.
    public static IReadOnlyList<string> NewestFirst(IEnumerable<string> ids)
    {
        return ids.Where(BackupRules.IsLauncherId)
            .OrderByDescending(id => BackupRules.CreatedOf(id))
            .ThenByDescending(NumberOf)
            .ThenByDescending(id => id, StringComparer.Ordinal)
            .ToList();
    }

    private static int NumberOf(string id)
    {
        int separator = id.LastIndexOf('_');
        return separator > 8 && int.TryParse(id[(separator + 1)..], out int number) && id.Count(character => character == '_') == 2 ? number : 1;
    }

    // A save-list row: the time from the id, the record's reason and fingerprint, and whether the files still match it (and, location given, whether it
    // comes from that save location).
    public static SaveBackupEntry EntryOf(string id, string profileId, string folder, SaveBackupManifest? manifest, IReadOnlyList<SaveFile> actual, SaveLocation? location = null)
    {
        string? problem = ManifestProblem(manifest, id, actual, location);
        return new SaveBackupEntry(id, profileId, BackupRules.CreatedOf(id) ?? DateTime.MinValue, manifest?.Reason, folder, manifest?.Fingerprint, problem is null, problem);
    }

    // A Deleted profiles row: as EntryOf, with the name the profile had when it was deleted.
    public static DeletedProfileEntry DeletedEntryOf(string profileId, string id, string folder, SaveBackupManifest? manifest, IReadOnlyList<SaveFile> actual, SaveLocation? location = null)
    {
        string? problem = ManifestProblem(manifest, id, actual, location);
        return new DeletedProfileEntry(DeletedBackupName(profileId, id), profileId, manifest?.ProfileName, BackupRules.CreatedOf(id) ?? DateTime.MinValue, folder, manifest?.Fingerprint, problem is null, problem);
    }

    // The Deleted profiles rows newest first (by the time in the id, then by name).
    public static IReadOnlyList<DeletedProfileEntry> DeletedNewestFirst(IEnumerable<DeletedProfileEntry> entries)
    {
        return entries.OrderByDescending(entry => entry.Deleted).ThenByDescending(entry => entry.Backup, StringComparer.Ordinal).ToList();
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by the save and profile actions and launcher/Tests/Rules/SaveBackupRulesTests.cs)
}
