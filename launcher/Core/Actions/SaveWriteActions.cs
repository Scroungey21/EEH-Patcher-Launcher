// FILE: launcher/Core/Actions/SaveWriteActions.cs
// WHAT: The shared write sequence of every save and profile write (BUILD_PROMPT 6.2 to 6.5), internal with no CLI command of its own (the Saves twin of PatchWriteActions): the save location of the run, the guards in order (GAME_RUNNING, session.lock and the save's own lock, RECOVERY_PENDING), left-overs swept, the profile store adopted, a work folder; the session sentinel around a live-save write with the put-back on failure; writing a save into the live key and LocalLow and checking it; and pruning.
// ROLE: Actions
// TALKS TO: launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Shapes/SaveBackupEntry.cs, launcher/Core/Shapes/SaveFingerprint.cs, launcher/Core/Shapes/SaveLocation.cs, launcher/Core/Shapes/SaveOperation.cs, launcher/Core/Shapes/SessionKind.cs, launcher/Core/Shapes/SessionSentinel.cs, launcher/Core/Rules/RecoveryRules.cs, launcher/Core/Rules/SaveBackupRules.cs, launcher/Core/Rules/SaveLocationRules.cs, launcher/Core/Rules/SaveRules.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/GameProcessConnection.cs, launcher/Core/Connections/PersistentFolderConnection.cs, launcher/Core/Connections/ProcessJobConnection.cs, launcher/Core/Connections/ProfileStoreConnection.cs, launcher/Core/Connections/SaveBackupConnection.cs, launcher/Core/Connections/SaveFolderConnection.cs, launcher/Core/Connections/SaveRegistryConnection.cs, launcher/Core/Connections/SessionConnection.cs, launcher/Core/Actions/ProfileStoreActions.cs, launcher/Core/Actions/SaveExportActions.cs, launcher/Core/Actions/SavesActions.cs
// EDIT HERE: the order of the guards is Guarded; the sentinel and the put-back are WithSentinel; the live write is WriteLive; the sentences are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

internal static class SaveWriteActions
{
    private const int StepTotal = 2;
    private const string WorkFolderMessage = "No work folder could be made in {0}. Nothing was changed.";
    private const string SentinelMessage = "The session record {0} could not be written. The save was not touched.";
    private const string KeyUnknownMessage = "reg.exe could not tell whether the save key {0} exists.";
    private const string DeleteMessage = "The save key {0} could not be removed: {1}.";
    private const string ImportMessage = "The save's registry file could not be imported into {0}: {1}.";
    private const string DatabaseMessage = "eeh_local.db could not be written in {0}.";
    private const string MismatchMessage = "The live save does not match what was written ({0}).";
    private const string PutBackDone = " The backup {0} was put back and checked, so the save is as it was.";
    private const string PutBackFailed = " The backup {0} could NOT be put back: the session record stays, and the Saves screen offers to restore it.";
    private static readonly TimeSpan StaleWork = TimeSpan.FromMinutes(10);

    // What a save or profile write carries: the save location, the game-running test (any epic.exe; a seam in tests), progress, the test hooks and the
    // work folder of this operation (empty until Guarded makes one). Nested on purpose like PatchWriteActions.OperationContext (launcher/DECISIONS.md):
    // it carries a delegate and the progress sink, so it is not data for Shapes.
    internal sealed record SaveContext(SaveLocation Location, Func<bool> GameRunning, IProgress<ProgressLine>? Progress, SavesActions.SaveTestHooks? Hooks, string Work);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The one way to make a SaveContext: the location handed in (tests) or the configured one (EEH_SAVE_KEY and EEH_SAVE_FOLDER, else the real save),
    // checked by SaveLocationRules; SAVE_LOCATION_INVALID otherwise, never a fall back to the real save.
    internal static (SaveContext? Context, ActionResult? Failure) ContextOf(
        SaveLocation? location, Func<bool>? gameRunning, IProgress<ProgressLine>? progress, SavesActions.SaveTestHooks? hooks)
    {
        (string Given, string Final) real = Resolved(PersistentFolderConnection.RealFolder);
        (string Given, string Final) data = Resolved(DataFolderConnection.Root);
        string? requested = PersistentFolderConnection.RequestedFolder;
        (SaveLocation? chosen, string? problem) = location is null
            ? SaveLocationRules.Choose(SaveRegistryConnection.RequestedKey, requested is null ? null : Resolved(requested), real, data)
            : (SaveLocationRules.Problem(location, Resolved(location.PersistentFolder).Final, real, data) is { } refused ? (null, refused) : (location, null));
        if (chosen is null)
        {
            return (null, ActionResult.Failure(ErrorCode.SaveLocationInvalid, $"{problem} Nothing was changed."));
        }
        var context = new SaveContext(chosen, gameRunning ?? AnyGameRunning, progress, hooks, string.Empty);
        return (context, null);
    }

    // A folder as written and with every link and junction followed (FileSystemConnection.FinalPath; the written form when it cannot be resolved).
    private static (string Given, string Final) Resolved(string folder) => (folder, FileSystemConnection.FinalPath(folder));

    // The one default game-running test of the save guards (any epic.exe), used by ContextOf and SavesActions' recovery report.
    internal static bool AnyGameRunning() => GameProcessConnection.IsAnyRunning();

    // The one GAME_RUNNING refusal of every save write and of Play (SaveRules' sentence).
    internal static ActionResult GameRunningFailure() => ActionResult.Failure(SaveRules.GameRunningRefusal.Code, SaveRules.GameRunningRefusal.Message);

    // Runs work under the guards, in order: GAME_RUNNING (when refuseGameRunning), session.lock and the save's own lock (OPERATION_IN_PROGRESS),
    // RECOVERY_PENDING (when refuseRecovery: a sentinel left by a crash); then left-overs are swept, the profile store is adopted and a work folder made
    // (removed afterwards). An exception inside work leaves the sentinel in place (a crash), only the locks are released.
    internal static ActionResult Guarded(SaveContext context, bool refuseGameRunning, bool refuseRecovery, string what, Func<SaveContext, ActionResult> work)
    {
        if (refuseGameRunning && context.GameRunning())
        {
            return GameRunningFailure();
        }
        using IDisposable? session = SessionConnection.LockSession();
        using IDisposable? save = session is null ? null : SessionConnection.LockSave(context.Location.Key, context.Location.PersistentFolder);
        if (session is null || save is null)
        {
            return ActionResult.Failure(RecoveryRules.InProgressRefusal.Code, RecoveryRules.InProgressRefusal.Message);
        }
        var refusal = refuseRecovery ? RecoveryRules.WriteRefusal(SessionConnection.SentinelExists(), SessionConnection.ReadSentinel(), false, TimeZoneInfo.Local) : null;
        if (refusal is not null)
        {
            return ActionResult.Failure(refusal.Value.Code, refusal.Value.Message);
        }
        SweepLeftovers();
        ProfileStoreActions.EnsureAdopted(DateTime.Now);
        ActionResult result = WithWorkFolder(folder => work(context with { Work = folder }));
        DataFolderConnection.AppendLogLine($"SaveWriteActions.Guarded: {what} on {context.Location.Key}: {(result.Ok ? "ok" : $"{result.Error!.Code}: {result.Error.Message}")}");
        return result;
    }

    // Runs work with a fresh work folder of the data folder, removed afterwards (also after an exception).
    internal static ActionResult WithWorkFolder(Func<string, ActionResult> work)
    {
        string? folder = SaveBackupConnection.CreateWorkFolder(DateTime.Now);
        if (folder is null)
        {
            return ActionResult.Failure(ErrorCode.Internal, string.Format(WorkFolderMessage, SaveBackupConnection.WorkRoot));
        }
        try
        {
            return work(folder);
        }
        finally
        {
            SaveBackupConnection.RemoveWorkFolder(folder);
        }
    }

    private static void SweepLeftovers()
    {
        SaveBackupConnection.RemoveStaleWriting();
        SaveBackupConnection.RemoveStaleWork(StaleWork);
        ProfileStoreConnection.RemoveLeftovers();
    }

    // Writes the sentinel (naming the checked backup), runs write, and removes the sentinel when write succeeded. When write failed, the backup is put
    // back into the live save and checked: the sentinel is removed when that worked and stays when it did not (the recovery note offers it).
    internal static ActionResult WithSentinel(SaveContext context, SaveOperation operation, string profileId, string? targetId, SaveBackupEntry backup, Func<ActionResult> write)
    {
        var sentinel = new SessionSentinel(SessionKind.Operation, operation, profileId, targetId, backup.Id, backup.Folder, SaveRules.WritingSave, DateTimeOffset.UtcNow,
            ProcessJobConnection.CurrentProcessId, context.Location.Key, context.Location.PersistentFolder);
        if (!SessionConnection.WriteSentinel(sentinel))
        {
            return ActionResult.Failure(ErrorCode.Internal, string.Format(SentinelMessage, SessionConnection.SentinelPath));
        }
        context.Hooks?.AfterSentinelWritten?.Invoke();
        ActionResult result = write();
        if (result.Ok)
        {
            SessionConnection.DeleteSentinel();
            return result;
        }
        SessionConnection.WriteSentinel(sentinel with { Step = SaveRules.PuttingBack });
        (SaveFingerprint? restored, _) = WriteLive(context, backup.Folder, backup.Fingerprint!, SaveRules.PuttingBack);
        if (restored is not null)
        {
            SessionConnection.DeleteSentinel();
        }
        string tail = string.Format(restored is not null ? PutBackDone : PutBackFailed, backup.Id);
        return ActionResult.Failure(result.Error!.Code, result.Error.Message + tail);
    }

    // Writes a save into the live key and LocalLow: the key deleted (when it exists), the source's save_registry.reg imported through the registry
    // connection's rewritten copy (none: no key), eeh_local.db put in place or removed (nothing else in LocalLow changes); then the live save is exported
    // again and compared with expected. source null is a first launch. Returns the live fingerprint, or the failure (REGISTRY_FAILED, SAVE_WRITE_FAILED,
    // VERIFY_MISMATCH); the caller puts its own backup back.
    internal static (SaveFingerprint? Actual, ActionResult? Failure) WriteLive(SaveContext context, string? source, SaveFingerprint expected, string step)
    {
        Report(context, step, 0);
        string? problem = ClearKey(context.Location.Key);
        if (problem is null && source is not null && SaveFolderConnection.HasRegistryFile(source))
        {
            problem = Import(context, SaveFolderConnection.RegistryFile(source));
        }
        if (problem is not null)
        {
            return (null, ActionResult.Failure(ErrorCode.RegistryFailed, problem));
        }
        if (!PutDatabase(context.Location.PersistentFolder, source))
        {
            return (null, ActionResult.Failure(ErrorCode.SaveWriteFailed, string.Format(DatabaseMessage, context.Location.PersistentFolder)));
        }
        Report(context, SaveRules.CheckingSave, 1);
        (SaveFingerprint? actual, string? exportProblem) = SaveExportActions.LiveFingerprint(context);
        if (actual is null || !SaveRules.SameSave(expected, actual))
        {
            return (null, ActionResult.Failure(ErrorCode.VerifyMismatch, string.Format(MismatchMessage, exportProblem ?? "key, registry values or eeh_local.db differ")));
        }
        Report(context, SaveRules.CheckingSave, StepTotal);
        Report(context, step, StepTotal);
        return (actual, null);
    }

    // The source's save_registry.reg moved to the location's key (SaveRules.Retargeted) and imported; the problem, or null.
    private static string? Import(SaveContext context, string registryFile)
    {
        string? text = SaveRegistryConnection.ReadText(registryFile);
        (string? copy, string? why) = text is null ? (null, $"{registryFile} cannot be read.") : SaveRules.Retargeted(text, SaveLocationRules.FullKeyName(context.Location.Key));
        (bool imported, string? failed) = copy is null ? (false, why) : SaveRegistryConnection.Import(copy, SaveLocationRules.FullKeyName(context.Location.Key), context.Work);
        return imported ? null : string.Format(ImportMessage, context.Location.Key, failed?.TrimEnd('.'));
    }

    private static string? ClearKey(string key)
    {
        bool? exists = SaveRegistryConnection.KeyExists(key);
        if (exists is null)
        {
            return string.Format(KeyUnknownMessage, key);
        }
        (bool deleted, string? why) = exists.Value ? SaveRegistryConnection.Delete(key) : (true, null);
        return deleted ? null : string.Format(DeleteMessage, key, why);
    }

    private static bool PutDatabase(string persistentFolder, string? source)
    {
        return source is not null && SaveFolderConnection.HasDatabase(source)
            ? PersistentFolderConnection.PutDatabase(SaveFolderConnection.DatabaseFile(source), persistentFolder)
            : PersistentFolderConnection.RemoveDatabase(persistentFolder);
    }

    // Removes a profile's oldest backups beyond backupsToKeep (settings.json), never one of protectedIds nor the backup a left sentinel names.
    internal static IReadOnlyList<string> Prune(string profileId, IReadOnlyCollection<string> protectedIds)
    {
        IReadOnlyList<string> ids = SaveBackupRules.NewestFirst(SaveBackupConnection.BackupIds(profileId));
        IReadOnlyList<string> kept = SaveBackupRules.ProtectedIds(profileId, protectedIds, SessionConnection.ReadSentinel());
        var removed = new List<string>();
        foreach (string id in SaveBackupRules.ToPrune(ids, DataFolderConnection.ReadSettings().BackupsToKeep, kept))
        {
            if (SaveBackupConnection.Remove(SaveBackupConnection.FolderOf(profileId, id)))
            {
                removed.Add(id);
            }
        }
        return removed;
    }

    internal static void Report(SaveContext context, string step, int done)
    {
        context.Progress?.Report(new ProgressLine(step, done, StepTotal));
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/SavesActions.cs and launcher/Core/Actions/ProfilesActions.cs)
}
