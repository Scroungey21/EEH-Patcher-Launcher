// FILE: launcher/Core/Actions/BackupActions.cs
// WHAT: The Backup action group (BUILD_PROMPT 5.2 Roll back, 7.1): list-backups lists the launcher's game-file backups of this install and the older restoration\backups\live_* deploy backups (read only), newest first, each with what rolling back would put in place, plus the ids of launcher backups whose record cannot be read; rollback puts one of them back, after backing up the current files.
// ROLE: Actions
// TALKS TO: launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/BackupEntry.cs, launcher/Core/Shapes/BackupFile.cs, launcher/Core/Shapes/BackupKind.cs, launcher/Core/Shapes/BackupManifest.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/Install.cs, launcher/Core/Shapes/PatchEvidence.cs, launcher/Core/Shapes/PatchOperation.cs, launcher/Core/Shapes/PatchState.cs, launcher/Core/Shapes/PatchWriteTarget.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Shapes/RollbackArguments.cs, launcher/Core/Rules/BackupRules.cs, launcher/Core/Rules/PatchOperationRules.cs, launcher/Core/Rules/PatchStateRules.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/GameBackupConnection.cs, launcher/Core/Connections/GameFolderConnection.cs, launcher/Core/Connections/RestorationFolderConnection.cs, launcher/Core/Actions/InstallActions.cs, launcher/Core/Actions/PatchActions.cs, launcher/Core/Actions/PatchEvidenceActions.cs, launcher/Core/Actions/PatchWriteActions.cs
// EDIT HERE: which backups belong to an install is LauncherBackups (backup.json's installFolder, links resolved) and DeployEntries (the install's own restoration folder); the checks before a rollback are BackupProblem (BACKUP_DAMAGED) after Find (BACKUP_NOT_FOUND).

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

public static class BackupActions
{
    public const string BackupsKey = "backups";
    public const string UnreadableKey = "unreadable";
    private const int CheckSteps = 2;
    private const string NotFoundMessage = "There is no backup \"{0}\" of this install. Choose one from list-backups (an id such as 20261206_140301 or live_20261205_193835).";
    private const string MissingIdMessage = "Name the backup to roll back to: \"backup\" must be an id from list-backups (such as 20261206_140301 or live_20261205_193835).";
    private const string UnreadableMessage = "The record (backup.json) of backup {0} cannot be read, so it cannot be told which install it belongs to or checked; it cannot be rolled back to. Nothing was changed.";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // Data {"install": Install, "backups": [BackupEntry...], "unreadable": [id...]}, newest first. Read only: every listed file is hashed, nothing is written.
    // "unreadable" names the launcher backup folders whose backup.json cannot be read or is incomplete (of any install: the record is what says which).
    public static ActionResult ListBackups(string? path)
    {
        ActionResult detected = InstallActions.Detect(path);
        if (!detected.Ok)
        {
            return detected;
        }
        var install = (Install)detected.Data![InstallActions.InstallKey]!;
        (PatchEvidence evidence, string? proofOverride) = PatchEvidenceActions.EvidenceOf(install);
        IReadOnlyList<BackupEntry> entries = Entries(install, evidence, proofOverride);
        IReadOnlyList<string> unreadable = UnreadableIds();
        DataFolderConnection.AppendLogLine(
            $"BackupActions.ListBackups: {entries.Count(entry => entry.Kind == BackupKind.Launcher)} launcher and {entries.Count(entry => entry.Kind == BackupKind.Deploy)} deploy backups of {install.Folder}, {unreadable.Count} unreadable records");
        return ActionResult.Success(new Dictionary<string, object?> { [InstallActions.InstallKey] = install, [BackupsKey] = entries, [UnreadableKey] = unreadable });
    }

    // Puts a backup's files back (BUILD_PROMPT 5.2): finds it among this install's backups (INVALID_ARGUMENT for no id, BACKUP_NOT_FOUND for anything else,
    // a path above all), checks that its files can be put back (BACKUP_DAMAGED otherwise: a changed or unreadable launcher backup, a damaged deploy backup),
    // then backs up the current files and writes the backup's. Data {"install", "patch" (after), "operation"}. gameRunning: a test seam; null asks Windows.
    public static ActionResult Rollback(RollbackArguments arguments, IProgress<ProgressLine>? progress, Func<string, bool>? gameRunning = null)
    {
        if (string.IsNullOrWhiteSpace(arguments.Backup))
        {
            return ActionResult.Failure(ErrorCode.InvalidArgument, MissingIdMessage);
        }
        ActionResult detected = InstallActions.Detect(arguments.Path);
        if (!detected.Ok)
        {
            return detected;
        }
        var install = (Install)detected.Data![InstallActions.InstallKey]!;
        (PatchEvidence evidence, string? proofOverride) = PatchEvidenceActions.EvidenceOf(install);
        progress?.Report(new ProgressLine(PatchOperationRules.CheckingBackup, 0, CheckSteps));
        BackupEntry? entry = BackupRules.Find(arguments.Backup, Entries(install, evidence, proofOverride));
        (ErrorCode Code, string Message)? problem = entry is null ? NotFound(arguments.Backup) : BackupProblem(install, entry);
        if (problem is not null)
        {
            DataFolderConnection.AppendLogLine($"BackupActions.Rollback: refused \"{arguments.Backup}\": {problem.Value.Code}: {problem.Value.Message}");
            return ActionResult.Failure(problem.Value.Code, problem.Value.Message);
        }
        progress?.Report(new ProgressLine(PatchOperationRules.CheckingBackup, CheckSteps, CheckSteps));
        PatchWriteActions.OperationContext context = PatchWriteActions.ContextOf(install, evidence, proofOverride, progress, gameRunning);
        IReadOnlyList<PatchWriteTarget> targets = TargetsOf(install, entry!);
        return PatchWriteActions.Guarded(context, PatchOperation.Rollback, PatchOperationRules.BackingUp, journal =>
        {
            var outcome = PatchWriteActions.WriteFiles(context, journal, targets, entry!.Id);
            return outcome.Failure is not null ? (outcome.Failure, outcome.KeepJournal) : (PatchActions.Done(install, outcome.Operation!), false);
        });
    }

    // The backup's files as write targets: each present file copied from the backup with its recorded hash, each absent one removed.
    private static IReadOnlyList<PatchWriteTarget> TargetsOf(Install install, BackupEntry entry)
    {
        return entry.Files
            .Select(file => new PatchWriteTarget(GameFolderConnection.PatchFilePathOf(file.Name)!, file.Present ? FilePathOf(install, entry, file.Name) : null, file.Present ? file.Sha256 : null))
            .ToList();
    }

    // An id that is not in the list: BACKUP_DAMAGED when it names a launcher backup folder whose record cannot be read (it is left out of every list,
    // because only the record says which install it belongs to), else BACKUP_NOT_FOUND.
    private static (ErrorCode Code, string Message) NotFound(string id)
    {
        return UnreadableIds().Contains(id, StringComparer.Ordinal)
            ? (ErrorCode.BackupDamaged, string.Format(UnreadableMessage, id))
            : (ErrorCode.BackupNotFound, string.Format(NotFoundMessage, id));
    }

    // This install's backups, both kinds, newest first.
    internal static IReadOnlyList<BackupEntry> Entries(Install install, PatchEvidence evidence, string? proofOverride)
    {
        IEnumerable<BackupEntry> launcher = LauncherBackups(install).Select(backup =>
            EntryOf(backup.Id, backup.Manifest, GameBackupConnection.FolderOf(backup.Id),
                GameBackupConnection.ReadFiles(backup.Id, backup.Manifest.Files.Select(file => file.Name)), evidence, proofOverride));
        return BackupRules.NewestFirst(launcher.Concat(DeployEntries(install, evidence, proofOverride)));
    }

    // The launcher backups whose backup.json reads as a complete record and names this install (links resolved on both sides), with their folder ids.
    internal static IReadOnlyList<(string Id, BackupManifest Manifest)> LauncherBackups(Install install)
    {
        string installFinal = FileSystemConnection.FinalPath(install.Folder);
        return GameBackupConnection.ExistingIds()
            .Where(BackupRules.IsLauncherId)
            .Select(id => (Id: id, Manifest: GameBackupConnection.ReadManifest(id)))
            .Where(backup => BackupRules.IsCompleteManifest(backup.Manifest) && BackupRules.SameFolder(FileSystemConnection.FinalPath(backup.Manifest!.InstallFolder), installFinal))
            .Select(backup => (backup.Id, backup.Manifest!))
            .ToList();
    }

    // The launcher backup folders (valid ids) whose backup.json is missing, not JSON of the record's shape, or incomplete.
    private static IReadOnlyList<string> UnreadableIds()
    {
        return GameBackupConnection.ExistingIds()
            .Where(id => BackupRules.IsLauncherId(id) && !BackupRules.IsCompleteManifest(GameBackupConnection.ReadManifest(id)))
            .ToList();
    }

    // One list entry; AssemblyState is what patch-state would say with these files in place.
    internal static BackupEntry EntryOf(string id, BackupManifest manifest, string folder, IReadOnlyList<BackupFile> files, PatchEvidence evidence, string? proofOverride)
    {
        return new BackupEntry(id, BackupKind.Launcher, BackupRules.CreatedOf(id) ?? manifest.CreatedUtc.LocalDateTime, manifest.Reason, manifest.RolledBackTo, folder, files,
            StateOfFiles(files, evidence, proofOverride));
    }

    // The restoration\backups\live_* folders of this install's restoration folder (none on a plain install).
    private static IEnumerable<BackupEntry> DeployEntries(Install install, PatchEvidence evidence, string? proofOverride)
    {
        string? restoration = install.RestorationFolder;
        if (restoration is null)
        {
            return [];
        }
        var names = GameFolderConnection.PatchFilePaths.Select(GameFolderConnection.FileNameOf).ToList();
        return RestorationFolderConnection.DeployBackupNames(restoration).Where(BackupRules.IsDeployId).Select(id =>
        {
            IReadOnlyList<BackupFile> files = RestorationFolderConnection.DeployBackupFiles(restoration, id, names);
            return new BackupEntry(id, BackupKind.Deploy, BackupRules.CreatedOf(id)!.Value, PatchOperation.Deploy, null,
                RestorationFolderConnection.DeployBackupFolder(restoration, id), files, StateOfFiles(files, evidence, proofOverride));
        }).ToList();
    }

    private static PatchState? StateOfFiles(IReadOnlyList<BackupFile> files, PatchEvidence evidence, string? proofOverride)
    {
        BackupFile? assembly = files.FirstOrDefault(file => file.Name == GameFolderConnection.FileNameOf(GameFolderConnection.LiveAssemblyPath));
        BackupFile? helper = files.FirstOrDefault(file => file.Name == GameFolderConnection.FileNameOf(GameFolderConnection.HelperPath));
        if (assembly is { Present: true, Sha256: null } || helper is { Present: true, Sha256: null })
        {
            return null;
        }
        return PatchStateRules.StateOf(assembly?.Sha256, helper?.Sha256, evidence, proofOverride);
    }

    // Null when the backup can be put back: every file is one the launcher writes; a deploy backup holds both files readable, each the .NET assembly it is
    // named for; a launcher backup still has a readable record that names this install and matches its files. Otherwise BACKUP_DAMAGED and the reason.
    private static (ErrorCode Code, string Message)? BackupProblem(Install install, BackupEntry entry)
    {
        string? problem;
        if (entry.Files.Count == 0 || entry.Files.Any(file => GameFolderConnection.PatchFilePathOf(file.Name) is null))
        {
            problem = $"Backup {entry.Id} holds files the launcher does not write.";
        }
        else if (entry.Kind == BackupKind.Deploy)
        {
            problem = entry.Files
                .Select(file => BackupRules.DeployFileProblem(file, file.Present ? FileSystemConnection.AssemblyNameOf(FilePathOf(install, entry, file.Name)) : null, entry.Id))
                .FirstOrDefault(found => found is not null);
        }
        else
        {
            BackupManifest? manifest = GameBackupConnection.ReadManifest(entry.Id);
            problem = !BackupRules.IsCompleteManifest(manifest)
                ? string.Format(UnreadableMessage, entry.Id)
                : BackupRules.ManifestProblem(manifest!, entry.Id, FileSystemConnection.FinalPath(manifest!.InstallFolder), FileSystemConnection.FinalPath(install.Folder), entry.Files);
        }
        return problem is null ? null : (ErrorCode.BackupDamaged, problem);
    }

    private static string FilePathOf(Install install, BackupEntry entry, string fileName)
    {
        return entry.Kind == BackupKind.Deploy
            ? RestorationFolderConnection.DeployBackupFilePath(install.RestorationFolder!, entry.Id, fileName)
            : GameBackupConnection.FilePath(entry.Id, fileName);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Cli/Program.cs and, from the Game files screen, by the app)
}
