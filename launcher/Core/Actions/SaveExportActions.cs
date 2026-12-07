// FILE: launcher/Core/Actions/SaveExportActions.cs
// WHAT: Reading and copying saves (BUILD_PROMPT 6.2), internal with no CLI command of its own: the live save's fingerprint, an export of the live save in the SaveGuard layout, a checked copy of a save into a folder (from the live save, another save folder or a first launch) with its backup.json read back and every hash compared, the data-folder backup of the live save (TakeBackup), the harness's explicit-folder export (ExportTo), a save folder's fingerprint and problems, and the backup lists.
// ROLE: Actions
// TALKS TO: launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/DeletedProfileEntry.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/Profile.cs, launcher/Core/Shapes/SaveBackupEntry.cs, launcher/Core/Shapes/SaveBackupManifest.cs, launcher/Core/Shapes/SaveBackupReason.cs, launcher/Core/Shapes/SaveSource.cs, launcher/Core/Shapes/SaveFile.cs, launcher/Core/Shapes/SaveFingerprint.cs, launcher/Core/Shapes/SaveLocation.cs, launcher/Core/Rules/SaveBackupRules.cs, launcher/Core/Rules/SaveRules.cs, launcher/Core/Connections/PersistentFolderConnection.cs, launcher/Core/Connections/SaveBackupConnection.cs, launcher/Core/Connections/SaveFolderConnection.cs, launcher/Core/Connections/SaveRegistryConnection.cs, launcher/Core/Actions/SaveWriteActions.cs
// EDIT HERE: the copy and its checks are StoreCopy, in order (copy, fingerprint, backup.json, read back, compare with the source); the sentences are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

internal static class SaveExportActions
{
    private const string LiveExportPrefix = "live-";
    private const string KeyUnknownMessage = "reg.exe could not tell whether the save key {0} exists";
    private const string ExportMessage = "the save key could not be exported: {0}";
    private const string CopyMessage = "the LocalLow save folder {0} could not be copied";
    private const string HadKeyMessage = "had_key.txt could not be written";
    private const string ManifestMessage = "backup.json could not be written";
    private const string ChangedMessage = "the live save changed while it was copied";
    private const string BackupMessage = "The backup of the save could not be written, or did not read back with the right hashes, in {0} ({1}). The save was not touched.";
    private const string BeginMessage = "no new backup folder could be made";
    private const string RenameMessage = "it could not be renamed";
    private const string UnreadableRegistryMessage = "Its save_registry.reg cannot be read.";


    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The live save's fingerprint: the key exported into the work folder (when it exists) and the live eeh_local.db hashed.
    internal static (SaveFingerprint? Fingerprint, string? Problem) LiveFingerprint(SaveWriteActions.SaveContext context)
    {
        string key = context.Location.Key;
        bool? exists = SaveRegistryConnection.KeyExists(key);
        if (exists is null)
        {
            return (null, string.Format(KeyUnknownMessage, key));
        }
        string? text = null;
        if (exists.Value)
        {
            string file = SaveBackupConnection.WorkFile(context.Work, $"{LiveExportPrefix}{Guid.NewGuid():N}.reg");
            (bool exported, string? why) = SaveRegistryConnection.Export(key, file);
            text = exported ? SaveRegistryConnection.ReadText(file) : null;
            if (text is null)
            {
                return (null, string.Format(ExportMessage, why));
            }
        }
        return (SaveRules.FingerprintOf(text, PersistentFolderConnection.DatabaseSha256(context.Location.PersistentFolder)), null);
    }

    // The fingerprint of a save folder from its files (no save_registry.reg: no key; no persistent\eeh_local.db: no db).
    internal static SaveFingerprint FolderFingerprint(string folder)
    {
        string? text = SaveFolderConnection.HasRegistryFile(folder) ? SaveRegistryConnection.ReadText(SaveFolderConnection.RegistryFile(folder)) : null;
        return SaveRules.FingerprintOf(text, SaveFolderConnection.DatabaseSha256(folder));
    }

    // Why a save folder must not be written into the live save, or null: a backup.json that no longer matches its files (expectedId null: its own id)
    // or that names another save location than location (when given), or a save_registry.reg the core would refuse to import. A folder without
    // backup.json (a harness export) is judged by its save_registry.reg alone.
    internal static string? FolderProblem(string folder, string? expectedId, SaveLocation? location = null)
    {
        if (SaveFolderConnection.HasManifest(folder))
        {
            SaveBackupManifest? manifest = SaveFolderConnection.ReadManifest(folder);
            string? problem = SaveBackupRules.ManifestProblem(manifest, expectedId ?? manifest?.Id ?? string.Empty, SaveFolderConnection.HashFiles(folder), location);
            if (problem is not null)
            {
                return problem;
            }
        }
        return RegistryFileProblem(folder);
    }

    // Why the folder's save_registry.reg could not be imported back (SaveRules.RegistryProblem), or null (also when there is none: no key).
    private static string? RegistryFileProblem(string folder)
    {
        if (!SaveFolderConnection.HasRegistryFile(folder))
        {
            return null;
        }
        string? text = SaveRegistryConnection.ReadText(SaveFolderConnection.RegistryFile(folder));
        return text is null ? UnreadableRegistryMessage : SaveRules.RegistryProblem(text);
    }

    // The live save exported into target (created) in the SaveGuard layout: save_registry.reg when the key exists, persistent\ when LocalLow exists
    // (without Logs), had_key.txt. Returns the fingerprint of what was written.
    internal static (SaveFingerprint? Fingerprint, string? Problem) ExportLayout(SaveWriteActions.SaveContext context, string target)
    {
        bool? exists = SaveRegistryConnection.KeyExists(context.Location.Key);
        if (exists is null)
        {
            return (null, string.Format(KeyUnknownMessage, context.Location.Key));
        }
        if (!SaveFolderConnection.WriteHadKey(target, SaveRules.HadKeyText(exists.Value)))
        {
            return (null, HadKeyMessage);
        }
        (bool exported, string? why) = exists.Value ? SaveRegistryConnection.Export(context.Location.Key, SaveFolderConnection.RegistryFile(target)) : (true, null);
        if (!exported)
        {
            return (null, string.Format(ExportMessage, why));
        }
        string persistent = context.Location.PersistentFolder;
        bool copied = !PersistentFolderConnection.Exists(persistent) || PersistentFolderConnection.CopyInto(persistent, SaveFolderConnection.PersistentFolder(target));
        return copied ? (FolderFingerprint(target), null) : (null, string.Format(CopyMessage, persistent));
    }

    // Copies a save into target and checks it: the copy (live export, a folder's layout, or had_key.txt "0" alone), profile.json when given, the
    // fingerprint, backup.json (id, profile, reason, every file's hash), the test hook, then the read-back: backup.json and every file hashed again, and
    // the copy compared with its source (the live save exported again, or the source folder's files). Returns the manifest, or the first problem. A copy
    // of the live save must also import back (SaveRules.RegistryProblem): a backup that could not be put back is no backup. backup.json records the
    // save location: this run's for the live save and a first launch, the source's own for a copy of another save folder.
    // checkingStep names the progress step of the read-back (1 then 2 of 2): checking-backup, or storing-slot for a switch, whose own backup already
    // reported checking-backup (a step never counts down within one run).
    internal static (SaveBackupManifest? Manifest, string? Problem) StoreCopy(SaveWriteActions.SaveContext context, SaveSource source, string? sourceFolder,
        string target, string id, string profileId, SaveBackupReason reason, Profile? profile, string checkingStep = SaveRules.CheckingBackup)
    {
        (SaveFingerprint? fingerprint, string? problem) = Copy(context, source, sourceFolder, target);
        problem ??= source == SaveSource.Live ? RegistryFileProblem(target) : null;
        if (fingerprint is null || problem is not null || (profile is not null && !SaveFolderConnection.WriteProfile(target, profile)))
        {
            return (null, problem ?? ManifestMessage);
        }
        SaveBackupManifest? origin = source == SaveSource.Folder ? SaveFolderConnection.ReadManifest(sourceFolder!) : null;
        var manifest = new SaveBackupManifest(id, profileId, reason == SaveBackupReason.ProfileDeleted ? profile?.Name : null, DateTimeOffset.UtcNow,
            reason, origin?.SaveKey ?? context.Location.Key, fingerprint, SaveFolderConnection.HashFiles(target), origin is null ? context.Location.PersistentFolder : origin.SaveFolder);
        if (!SaveFolderConnection.WriteManifest(target, manifest))
        {
            return (null, ManifestMessage);
        }
        context.Hooks?.BeforeBackupCheck?.Invoke(target);
        SaveWriteActions.Report(context, checkingStep, 1);
        problem = SaveBackupRules.ManifestProblem(SaveFolderConnection.ReadManifest(target), id, SaveFolderConnection.HashFiles(target))
            ?? SourceProblem(context, source, sourceFolder, target, fingerprint);
        if (problem is null)
        {
            SaveWriteActions.Report(context, checkingStep, 2);
        }
        return problem is null ? (manifest, null) : (null, problem);
    }

    private static (SaveFingerprint? Fingerprint, string? Problem) Copy(SaveWriteActions.SaveContext context, SaveSource source, string? sourceFolder, string target)
    {
        if (source == SaveSource.Live)
        {
            return ExportLayout(context, target);
        }
        bool copied = source == SaveSource.Folder
            ? SaveFolderConnection.CopyLayout(sourceFolder!, target)
            : SaveFolderConnection.WriteHadKey(target, SaveRules.HadKeyText(false));
        return copied ? (FolderFingerprint(target), null) : (null, $"the save could not be copied from {sourceFolder ?? "a first launch"}");
    }

    // The copy against its source: the live save exported again (same save), or the source folder's layout files (same paths, sizes, hashes).
    private static string? SourceProblem(SaveWriteActions.SaveContext context, SaveSource source, string? sourceFolder, string target, SaveFingerprint written)
    {
        if (source == SaveSource.Live)
        {
            (SaveFingerprint? live, string? problem) = LiveFingerprint(context);
            return problem ?? (SaveRules.SameSave(written, live!) ? null : ChangedMessage);
        }
        if (source == SaveSource.FirstLaunch)
        {
            return null;
        }
        string[] extra = [SaveFolderConnection.ManifestFileName, SaveFolderConnection.ProfileFileName];
        return SaveBackupRules.FilesProblem(
            SaveBackupRules.Without(SaveFolderConnection.HashFiles(sourceFolder!), extra), SaveBackupRules.Without(SaveFolderConnection.HashFiles(target), extra));
    }

    // A checked backup of the live save into backups\saves\<profileId>\<new id>\ (through <id>.writing and a rename); SAVE_BACKUP_FAILED leaves nothing.
    internal static (SaveBackupEntry? Entry, ActionResult? Failure) TakeBackup(SaveWriteActions.SaveContext context, string profileId, SaveBackupReason reason)
    {
        SaveWriteActions.Report(context, SaveRules.BackingUp, 0);
        string id = SaveBackupRules.NewId(SaveBackupConnection.TakenIds(profileId), DateTime.Now);
        string folder = SaveBackupConnection.FolderOf(profileId, id);
        (SaveBackupManifest? manifest, string? problem) = WriteCheckedBackup(folder, writing => StoreCopy(context, SaveSource.Live, null, writing, id, profileId, reason, null));
        if (manifest is null)
        {
            return (null, ActionResult.Failure(ErrorCode.SaveBackupFailed, string.Format(BackupMessage, folder, problem)));
        }
        SaveWriteActions.Report(context, SaveRules.BackingUp, 2);
        return (SaveBackupRules.EntryOf(id, profileId, folder, manifest, manifest.Files), null);
    }

    // The one way a backup folder is written: <folder>.writing made, store fills and checks it, then the rename to folder; on any failure the
    // .writing folder is removed and nothing is left. Returns the manifest, or the problem.
    internal static (SaveBackupManifest? Manifest, string? Problem) WriteCheckedBackup(string folder, Func<string, (SaveBackupManifest? Manifest, string? Problem)> store)
    {
        string? writing = SaveBackupConnection.BeginWriting(folder);
        (SaveBackupManifest? manifest, string? problem) = writing is null ? (null, BeginMessage) : store(writing);
        if (manifest is not null && SaveBackupConnection.FinishWriting(writing!, folder))
        {
            return (manifest, null);
        }
        if (writing is not null)
        {
            SaveBackupConnection.Remove(writing);
        }
        return (null, problem ?? RenameMessage);
    }

    // The harness's export into an explicit folder (empty or missing): the exact SaveGuard layout, no backup.json, read back (every file hashed again)
    // and compared with a second export of the live save. Returns the fingerprint, or SAVE_BACKUP_FAILED.
    internal static (SaveFingerprint? Fingerprint, ActionResult? Failure) ExportTo(SaveWriteActions.SaveContext context, string folder)
    {
        SaveWriteActions.Report(context, SaveRules.Exporting, 0);
        (SaveFingerprint? fingerprint, string? problem) = ExportLayout(context, folder);
        if (fingerprint is not null)
        {
            IReadOnlyList<SaveFile> written = SaveFolderConnection.HashFiles(folder);
            context.Hooks?.BeforeBackupCheck?.Invoke(folder);
            problem = SaveBackupRules.FilesProblem(written, SaveFolderConnection.HashFiles(folder)) ?? SourceProblem(context, SaveSource.Live, null, folder, fingerprint);
        }
        if (problem is not null)
        {
            return (null, ActionResult.Failure(ErrorCode.SaveBackupFailed, string.Format(BackupMessage, folder, problem)));
        }
        SaveWriteActions.Report(context, SaveRules.Exporting, 2);
        return (fingerprint, null);
    }

    // A profile's backups, newest first, each checked against its backup.json (and, location given, listed as not intact when taken elsewhere).
    internal static IReadOnlyList<SaveBackupEntry> BackupEntries(string profileId, SaveLocation? location = null)
    {
        return SaveBackupRules.NewestFirst(SaveBackupConnection.BackupIds(profileId))
            .Select(id => EntryOfBackup(profileId, id, location))
            .ToList();
    }

    internal static SaveBackupEntry EntryOfBackup(string profileId, string id, SaveLocation? location = null)
    {
        string folder = SaveBackupConnection.FolderOf(profileId, id);
        return SaveBackupRules.EntryOf(id, profileId, folder, SaveFolderConnection.ReadManifest(folder), SaveFolderConnection.HashFiles(folder), location);
    }

    // Every deleted profile's kept backup, newest first.
    internal static IReadOnlyList<DeletedProfileEntry> DeletedEntries(SaveLocation? location = null)
    {
        return SaveBackupRules.DeletedNewestFirst(SaveBackupConnection.DeletedBackups()
            .Where(pair => SaveBackupRules.ParseDeletedBackup(SaveBackupRules.DeletedBackupName(pair.ProfileId, pair.Id)) is not null)
            .Select(pair => DeletedEntry(pair.ProfileId, pair.Id, location)));
    }

    internal static DeletedProfileEntry DeletedEntry(string profileId, string id, SaveLocation? location = null)
    {
        string folder = SaveBackupConnection.DeletedFolderOf(profileId, id);
        return SaveBackupRules.DeletedEntryOf(profileId, id, folder, SaveFolderConnection.ReadManifest(folder), SaveFolderConnection.HashFiles(folder), location);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/SaveWriteActions.cs, launcher/Core/Actions/SavesActions.cs and launcher/Core/Actions/ProfilesActions.cs)
}
