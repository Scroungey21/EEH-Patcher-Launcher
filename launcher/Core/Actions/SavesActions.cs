// FILE: launcher/Core/Actions/SavesActions.cs
// WHAT: The Saves action group (BUILD_PROMPT 5.3, 6.2 to 6.5, 7.1): save-state (where the save is, its fingerprint, the active profile, the recovery state), save-list (a profile's backups, newest first), save-backup (Back up now, or the harness's export into a folder), save-restore (a backup of the active profile, or any SaveGuard folder), save-reset (a first launch, backed up first), recover (the crash sentinel: report, keep or restore; for a Play sentinel whether the game still runs) and save-integrity (the five save tests of the ledger).
// ROLE: Actions
// TALKS TO: launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/Install.cs, launcher/Core/Shapes/LedgerEntry.cs, launcher/Core/Shapes/Profile.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Shapes/RecoverArguments.cs, launcher/Core/Shapes/RecoveryChoice.cs, launcher/Core/Shapes/RecoveryReport.cs, launcher/Core/Shapes/SaveBackupArguments.cs, launcher/Core/Shapes/SaveBackupEntry.cs, launcher/Core/Shapes/SaveBackupReason.cs, launcher/Core/Shapes/SaveFingerprint.cs, launcher/Core/Shapes/SaveListArguments.cs, launcher/Core/Shapes/SaveLocation.cs, launcher/Core/Shapes/SaveOperation.cs, launcher/Core/Shapes/SaveOperationResult.cs, launcher/Core/Shapes/SaveResetArguments.cs, launcher/Core/Shapes/SaveRestoreArguments.cs, launcher/Core/Shapes/SessionKind.cs, launcher/Core/Shapes/SessionSentinel.cs, launcher/Core/Rules/BackupRules.cs, launcher/Core/Rules/LedgerRules.cs, launcher/Core/Rules/ProfileRules.cs, launcher/Core/Rules/RecoveryRules.cs, launcher/Core/Rules/SaveRules.cs, launcher/Core/Connections/ProfileStoreConnection.cs, launcher/Core/Connections/RestorationFolderConnection.cs, launcher/Core/Connections/SaveBackupConnection.cs, launcher/Core/Connections/SaveFolderConnection.cs, launcher/Core/Connections/SessionConnection.cs, launcher/Core/Actions/InstallActions.cs, launcher/Core/Actions/ProfileStoreActions.cs, launcher/Core/Actions/SaveExportActions.cs, launcher/Core/Actions/SaveWriteActions.cs, launcher/Core/Shapes/ActiveProfileRecord.cs
// EDIT HERE: the result keys, the progress step names (copies of SaveRules, for the screens) and the sentences are the constants in SETUP; the shared write sequence is launcher/Core/Actions/SaveWriteActions.cs.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

public static class SavesActions
{
    public const string LocationKey = "location";
    public const string LiveKey = "live";
    public const string ActiveProfileKey = "activeProfile";
    public const string RecoveryKey = "recovery";
    public const string ProfileKey = "profile";
    public const string BackupsKey = "backups";
    public const string OperationKey = "operation";
    public const string RowsKey = "rows";
    // The progress steps a screen may show (Screens may not import Rules).
    public const string BackingUpStep = SaveRules.BackingUp;
    public const string CheckingBackupStep = SaveRules.CheckingBackup;
    public const string ExportingStep = SaveRules.Exporting;
    public const string WritingSaveStep = SaveRules.WritingSave;
    public const string CheckingSaveStep = SaveRules.CheckingSave;
    public const string PuttingBackStep = SaveRules.PuttingBack;
    public const string StoringSlotStep = SaveRules.StoringSlot;
    public const string CopyingStep = SaveRules.Copying;
    private const string FolderInUseMessage = "The folder {0} is not empty; a save is exported only into a new or empty folder. Nothing was changed.";
    private const string OneSourceMessage = "Give exactly one of \"backup\" (a backup id of the active profile) and \"folder\" (a save folder). Nothing was changed.";
    private const string BackupNotFoundMessage = "There is no backup {0} of the active profile. Nothing was changed.";
    private const string SaveNotFoundMessage = "{0} holds no save (none of save_registry.reg, persistent and had_key.txt). Nothing was changed.";
    private const string DamagedMessage = "The save in {0} cannot be restored: {1} Nothing was changed.";
    private const string ProfileNotFoundMessage = "There is no profile {0}.";
    private const string SentinelUnreadableMessage = "The session record cannot be read, so its backup is unknown; choose Keep current. Nothing was changed.";

    // Test seams for the safety rules (launcher/DECISIONS.md, Phase 3 build A): BeforeBackupCheck gets a just-written backup folder before its read-back
    // (a test damages a file there), AfterSentinelWritten runs right after the session sentinel is written (a test throws to simulate a crash). Public
    // because the actions taking it are public; nested here because it carries delegates (not data for Shapes). Production passes null.
    public sealed record SaveTestHooks(Action<string>? BeforeBackupCheck = null, Action? AfterSentinelWritten = null);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // save-state: the location, the live save's fingerprint, the active profile (adopted when the session lock is free) and the recovery report. Reads only.
    public static ActionResult GetState(SaveLocation? location = null)
    {
        (SaveWriteActions.SaveContext? context, ActionResult? failure) = SaveWriteActions.ContextOf(location, null, null, null);
        if (context is null)
        {
            return failure!;
        }
        ProfileStoreActions.TryAdopt();
        return SaveWriteActions.WithWorkFolder(work =>
        {
            (SaveFingerprint? live, string? problem) = SaveExportActions.LiveFingerprint(context with { Work = work });
            if (live is null)
            {
                return ActionResult.Failure(ErrorCode.RegistryFailed, $"The save could not be read: {problem}.");
            }
            IReadOnlyList<Profile> profiles = ProfileStoreActions.Profiles();
            string? active = ProfileStoreActions.ActiveId(profiles);
            Profile? profile = ProfileStoreActions.Find(profiles, active);
            return ActionResult.Success(new Dictionary<string, object?>
            {
                [LocationKey] = context.Location,
                [LiveKey] = live,
                [ActiveProfileKey] = profile is null ? null : ProfileStoreActions.EntryOf(profile, active),
                [RecoveryKey] = CurrentReport(null, context.GameRunning),
            });
        });
    }

    // save-list: one profile's backups (the active one when none is named), newest first, each checked against its backup.json. Reads only.
    public static ActionResult ListBackups(SaveListArguments arguments)
    {
        ProfileStoreActions.TryAdopt();
        IReadOnlyList<Profile> profiles = ProfileStoreActions.Profiles();
        string? active = ProfileStoreActions.ActiveId(profiles);
        Profile? profile = ProfileStoreActions.Find(profiles, arguments.ProfileId ?? active);
        if (profile is null)
        {
            return ActionResult.Failure(ErrorCode.ProfileNotFound, string.Format(ProfileNotFoundMessage, arguments.ProfileId ?? "active"));
        }
        return ActionResult.Success(new Dictionary<string, object?>
        {
            [ProfileKey] = ProfileStoreActions.EntryOf(profile, active),
            [BackupsKey] = SaveExportActions.BackupEntries(profile.Id),
        });
    }

    // save-backup: Back up now (a checked backup into the active profile's backups, then pruning), or with "folder" the harness's export into a new or
    // empty folder (exact SaveGuard layout, no backup.json). Refused while epic.exe runs; allowed while a recovery is pending (it writes no save).
    public static ActionResult BackUp(SaveBackupArguments arguments, IProgress<ProgressLine>? progress, SaveLocation? location = null, Func<bool>? gameRunning = null, SaveTestHooks? hooks = null)
    {
        if (arguments.Folder is not null && !SaveFolderConnection.IsEmptyOrMissing(arguments.Folder))
        {
            return ActionResult.Failure(ErrorCode.InvalidArgument, string.Format(FolderInUseMessage, arguments.Folder));
        }
        (SaveWriteActions.SaveContext? context, ActionResult? failure) = SaveWriteActions.ContextOf(location, gameRunning, progress, hooks);
        return context is null ? failure! : SaveWriteActions.Guarded(context, true, false, "save-backup", work => BackUpWork(work, arguments.Folder));
    }

    private static ActionResult BackUpWork(SaveWriteActions.SaveContext context, string? folder)
    {
        string active = ProfileStoreActions.ActiveId(ProfileStoreActions.Profiles())!;
        if (folder is not null)
        {
            (SaveFingerprint? exported, ActionResult? exportFailure) = SaveExportActions.ExportTo(context, folder);
            return exported is null ? exportFailure! : OperationResult(new SaveOperationResult(SaveOperation.SaveBackup, active, null, exported, exported, folder, []));
        }
        (SaveBackupEntry? backup, ActionResult? failure) = SaveExportActions.TakeBackup(context, active, SaveBackupReason.Manual);
        if (backup is null)
        {
            return failure!;
        }
        IReadOnlyList<string> pruned = SaveWriteActions.Prune(active, [backup.Id]);
        return OperationResult(new SaveOperationResult(SaveOperation.SaveBackup, active, backup, backup.Fingerprint!, backup.Fingerprint!, null, pruned));
    }

    // save-restore: a backup of the active profile ("backup") or a SaveGuard folder ("folder") becomes the live save: argument checks, the location, the
    // source (BACKUP_NOT_FOUND, SAVE_NOT_FOUND, BACKUP_DAMAGED), then the guards, a checked before_restore backup, the sentinel, the write and its check.
    public static ActionResult Restore(SaveRestoreArguments arguments, IProgress<ProgressLine>? progress, SaveLocation? location = null, Func<bool>? gameRunning = null, SaveTestHooks? hooks = null)
    {
        if (string.IsNullOrEmpty(arguments.Backup) == string.IsNullOrEmpty(arguments.Folder))
        {
            return ActionResult.Failure(ErrorCode.InvalidArgument, OneSourceMessage);
        }
        (SaveWriteActions.SaveContext? context, ActionResult? failure) = SaveWriteActions.ContextOf(location, gameRunning, progress, hooks);
        if (context is null)
        {
            return failure!;
        }
        (string? source, ActionResult? sourceFailure) = arguments.Backup is { Length: > 0 } id ? BackupSource(id, context.Location) : FolderSource(arguments.Folder!, context.Location);
        if (source is null)
        {
            return sourceFailure!;
        }
        return SaveWriteActions.Guarded(context, true, true, "save-restore", work => WriteFrom(work, source, SaveOperation.SaveRestore, SaveBackupReason.BeforeRestore, arguments.Backup, null));
    }

    private static (string? Folder, ActionResult? Failure) BackupSource(string id, SaveLocation location)
    {
        string? active = ProfileStoreActions.ActiveId(ProfileStoreActions.Profiles());
        string? folder = active is not null && BackupRules.IsLauncherId(id) ? SaveBackupConnection.FolderOf(active, id) : null;
        if (folder is null || !SaveFolderConnection.Exists(folder))
        {
            return (null, ActionResult.Failure(ErrorCode.BackupNotFound, string.Format(BackupNotFoundMessage, id)));
        }
        string? problem = SaveExportActions.FolderProblem(folder, id, location);
        return problem is null ? (folder, null) : (null, ActionResult.Failure(ErrorCode.BackupDamaged, string.Format(DamagedMessage, folder, problem)));
    }

    private static (string? Folder, ActionResult? Failure) FolderSource(string folder, SaveLocation location)
    {
        if (!SaveFolderConnection.HasSaveLayout(folder))
        {
            return (null, ActionResult.Failure(ErrorCode.SaveNotFound, string.Format(SaveNotFoundMessage, folder)));
        }
        string? problem = SaveExportActions.FolderProblem(folder, null, location);
        return problem is null ? (folder, null) : (null, ActionResult.Failure(ErrorCode.BackupDamaged, string.Format(DamagedMessage, folder, problem)));
    }

    // save-reset: a first launch (no key, no eeh_local.db) after a checked before_reset backup (Reset is undone by restoring it); with "folder" the
    // pre-reset save is also exported there first (the harness's reset_save).
    public static ActionResult Reset(SaveResetArguments arguments, IProgress<ProgressLine>? progress, SaveLocation? location = null, Func<bool>? gameRunning = null, SaveTestHooks? hooks = null)
    {
        if (arguments.Folder is not null && !SaveFolderConnection.IsEmptyOrMissing(arguments.Folder))
        {
            return ActionResult.Failure(ErrorCode.InvalidArgument, string.Format(FolderInUseMessage, arguments.Folder));
        }
        (SaveWriteActions.SaveContext? context, ActionResult? failure) = SaveWriteActions.ContextOf(location, gameRunning, progress, hooks);
        if (context is null)
        {
            return failure!;
        }
        return SaveWriteActions.Guarded(context, true, true, "save-reset", work =>
        {
            ActionResult? exportFailure = arguments.Folder is null ? null : SaveExportActions.ExportTo(work, arguments.Folder).Failure;
            return exportFailure ?? WriteFrom(work, null, SaveOperation.SaveReset, SaveBackupReason.BeforeReset, null, arguments.Folder);
        });
    }

    // The restore and reset sequence under the guards: a checked backup of the live save, the sentinel, the write of source (null: a first launch) and
    // its check, then pruning (never the new backup nor the one restored from).
    private static ActionResult WriteFrom(SaveWriteActions.SaveContext context, string? source, SaveOperation operation, SaveBackupReason reason, string? sourceId, string? exportedTo)
    {
        string active = ProfileStoreActions.ActiveId(ProfileStoreActions.Profiles())!;
        if (source is not null && !SaveFolderConnection.Exists(source))
        {
            return ActionResult.Failure(ErrorCode.BackupNotFound, string.Format(BackupNotFoundMessage, sourceId ?? source));
        }
        (SaveBackupEntry? backup, ActionResult? failure) = SaveExportActions.TakeBackup(context, active, reason);
        if (backup is null)
        {
            return failure!;
        }
        SaveFingerprint expected = source is null ? SaveRules.FirstLaunch : SaveExportActions.FolderFingerprint(source);
        SaveFingerprint? after = null;
        ActionResult written = SaveWriteActions.WithSentinel(context, operation, active, null, backup, () =>
        {
            (after, ActionResult? writeFailure) = SaveWriteActions.WriteLive(context, source, expected, SaveRules.WritingSave);
            return writeFailure ?? ActionResult.Success(new Dictionary<string, object?>());
        });
        if (!written.Ok)
        {
            return written;
        }
        IReadOnlyList<string> pruned = SaveWriteActions.Prune(active, sourceId is null ? [backup.Id] : [backup.Id, sourceId]);
        return OperationResult(new SaveOperationResult(operation, active, backup, backup.Fingerprint!, after!, exportedTo, pruned));
    }

    private static ActionResult OperationResult(SaveOperationResult operation)
    {
        return ActionResult.Success(new Dictionary<string, object?> { [OperationKey] = operation });
    }

    // The recovery report as on disk now: a sentinel and whether another process holds session.lock (the caller's own lock is not "another"); for a
    // Play sentinel also whether an epic.exe still runs (Phase 4).
    private static RecoveryReport CurrentReport(RecoveryChoice? resolved, Func<bool>? gameRunning)
    {
        bool present = SessionConnection.SentinelExists();
        SessionSentinel? sentinel = SessionConnection.ReadSentinel();
        return RecoveryRules.Report(present, sentinel, present && SessionConnection.IsSessionLocked(), SentinelBackup(sentinel), resolved, GameStillRunning(sentinel, gameRunning));
    }

    // Phase 4: asked only for a Play sentinel (an operation's report stays as in Phase 3); gameRunning is the seam, else any epic.exe.
    private static bool GameStillRunning(SessionSentinel? sentinel, Func<bool>? gameRunning)
    {
        return sentinel?.Kind == SessionKind.Play && (gameRunning ?? SaveWriteActions.AnyGameRunning)();
    }

    private static SaveBackupEntry? SentinelBackup(SessionSentinel? sentinel, SaveLocation? location = null)
    {
        bool known = sentinel is not null && ProfileRules.IsId(sentinel.ProfileId) && BackupRules.IsLauncherId(sentinel.BackupId);
        return known && SaveFolderConnection.Exists(SaveBackupConnection.FolderOf(sentinel!.ProfileId, sentinel.BackupId!))
            ? SaveExportActions.EntryOfBackup(sentinel.ProfileId, sentinel.BackupId!, location)
            : null;
    }

    // recover: without a choice, the report only. "keep": the sentinel is removed (the live save and the backup stay). "restore": the live save is backed
    // up (before_recover), the sentinel's backup is written and checked, its profile made active (a switch's slot of it removed), the sentinel removed.
    // A choice with nothing pending is ok with pending false and resolved null.
    public static ActionResult Recover(RecoverArguments arguments, IProgress<ProgressLine>? progress, SaveLocation? location = null, Func<bool>? gameRunning = null, SaveTestHooks? hooks = null)
    {
        if (arguments.Choice is null || !SessionConnection.SentinelExists())
        {
            return RecoveryResult(CurrentReport(null, gameRunning), null);
        }
        if (arguments.Choice == RecoveryChoice.Keep)
        {
            return KeepCurrent(gameRunning);
        }
        (SaveWriteActions.SaveContext? context, ActionResult? failure) = SaveWriteActions.ContextOf(location, gameRunning, progress, hooks);
        return context is null ? failure! : SaveWriteActions.Guarded(context, true, false, "recover restore", RestoreSentinelBackup);
    }

    private static ActionResult KeepCurrent(Func<bool>? gameRunning)
    {
        using IDisposable? held = SessionConnection.LockSession();
        if (held is null)
        {
            return ActionResult.Failure(RecoveryRules.InProgressRefusal.Code, RecoveryRules.InProgressRefusal.Message);
        }
        SessionSentinel? sentinel = SessionConnection.ReadSentinel();
        bool present = SessionConnection.SentinelExists();
        if (present && !SessionConnection.DeleteSentinel())
        {
            return ActionResult.Failure(ErrorCode.Internal, $"The session record {SessionConnection.SentinelPath} could not be removed.");
        }
        return RecoveryResult(RecoveryRules.Report(false, sentinel, false, SentinelBackup(sentinel), present ? RecoveryChoice.Keep : null, GameStillRunning(sentinel, gameRunning)), null);
    }

    private static ActionResult RestoreSentinelBackup(SaveWriteActions.SaveContext context)
    {
        SessionSentinel? sentinel = SessionConnection.ReadSentinel();
        if (!SessionConnection.SentinelExists())
        {
            return RecoveryResult(CurrentReport(null, context.GameRunning), null);
        }
        (SaveBackupEntry? backup, ActionResult? refused) = SentinelSource(sentinel, context.Location);
        if (backup is null)
        {
            return refused!;
        }
        string owner = ProfileStoreActions.ActiveId(ProfileStoreActions.Profiles()) ?? sentinel!.ProfileId;
        (SaveBackupEntry? before, ActionResult? failure) = SaveExportActions.TakeBackup(context, owner, SaveBackupReason.BeforeRecover);
        if (before is null)
        {
            return failure!;
        }
        SessionConnection.WriteSentinel(sentinel! with { Step = SaveRules.PuttingBack });
        (SaveFingerprint? after, ActionResult? writeFailure) = SaveWriteActions.WriteLive(context, backup.Folder, backup.Fingerprint!, SaveRules.PuttingBack);
        if (after is null)
        {
            return writeFailure!;
        }
        return FinishRecovery(sentinel!, before, after, owner, GameStillRunning(sentinel, context.GameRunning));
    }

    // The sentinel's backup when it may be written into location: SAVE_LOCATION_INVALID when the sentinel names another save location (Keep current
    // is the way out), BACKUP_DAMAGED when its backup is gone, damaged or from another location, or the sentinel cannot be read.
    private static (SaveBackupEntry? Backup, ActionResult? Refused) SentinelSource(SessionSentinel? sentinel, SaveLocation location)
    {
        string? elsewhere = sentinel is null ? null : RecoveryRules.LocationProblem(sentinel, location);
        if (elsewhere is not null)
        {
            return (null, ActionResult.Failure(ErrorCode.SaveLocationInvalid, elsewhere));
        }
        SaveBackupEntry? backup = SentinelBackup(sentinel, location);
        if (backup is not null && backup.Intact)
        {
            return (backup, null);
        }
        string why = sentinel is null ? SentinelUnreadableMessage : string.Format(DamagedMessage, backup?.Folder ?? sentinel.BackupFolder, backup?.Problem ?? "it no longer exists.");
        return (null, ActionResult.Failure(ErrorCode.BackupDamaged, why));
    }

    private static ActionResult FinishRecovery(SessionSentinel sentinel, SaveBackupEntry before, SaveFingerprint after, string owner, bool gameRunning)
    {
        ProfileStoreConnection.WriteActive(new ActiveProfileRecord(sentinel.ProfileId, DateTimeOffset.UtcNow));
        if (sentinel.Operation == SaveOperation.ProfileSwitch)
        {
            ProfileStoreConnection.RemoveSlot(sentinel.ProfileId);
        }
        SessionConnection.DeleteSentinel();
        IReadOnlyList<string> pruned = SaveWriteActions.Prune(owner, [before.Id, sentinel.BackupId!]);
        var operation = new SaveOperationResult(SaveOperation.RecoverRestore, sentinel.ProfileId, before, before.Fingerprint!, after, null, pruned);
        return RecoveryResult(RecoveryRules.Report(false, sentinel, false, SentinelBackup(sentinel), RecoveryChoice.Restore, gameRunning), operation);
    }

    private static ActionResult RecoveryResult(RecoveryReport report, SaveOperationResult? operation)
    {
        return ActionResult.Success(new Dictionary<string, object?> { [RecoveryKey] = report, [OperationKey] = operation });
    }

    // save-integrity: the latest ledger row of each of the five save tests of the install's restoration\data\results.jsonl (none without a ledger).
    public static ActionResult ReadIntegrity(string? path)
    {
        ActionResult detected = InstallActions.Detect(path);
        if (!detected.Ok)
        {
            return detected;
        }
        string? restoration = ((Install)detected.Data![InstallActions.InstallKey]!).RestorationFolder;
        string? text = restoration is null ? null : RestorationFolderConnection.ReadLedgerText(restoration);
        IReadOnlyList<LedgerEntry> rows = text is null ? [] : LedgerRules.Latest(LedgerRules.Parse(text), LedgerRules.IntegrityTests);
        return ActionResult.Success(new Dictionary<string, object?> { [RowsKey] = rows });
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Cli/Program.cs and the Saves screen)
}
