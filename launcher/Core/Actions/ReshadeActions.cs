// FILE: launcher/Core/Actions/ReshadeActions.cs
// WHAT: The ReShade group of the optional ReShade add-on (2026-12-13; CLI reshade-status and reshade-remove, plus the app-only CheckAtStart and the Settings switch): the status of a game folder (on/off, who installed it, its version, the newest release found, an update offered only for the launcher's own install, the launcher's files that changed, an interrupted operation), the newest release read on request, the daily check at start (only for a ReShade the launcher installed, at most once a day, only while the switch is on; nothing else is ever contacted), and remove (only the launcher's files that still hold its bytes are deleted, a changed one is left and named; an adopted ReShade gets the user's own DLL back from its backup). A user's own ReShade is never changed here.
// ROLE: Actions
// TALKS TO: launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/Install.cs, launcher/Core/Shapes/ReshadeArguments.cs, launcher/Core/Shapes/ReshadeJournalEntry.cs, launcher/Core/Shapes/ReshadeOwner.cs, launcher/Core/Shapes/ReshadeRecord.cs, launcher/Core/Shapes/ReshadeRelease.cs, launcher/Core/Shapes/ReshadeStatus.cs, launcher/Core/Rules/ReshadePackageRules.cs, launcher/Core/Rules/ReshadeReleaseRules.cs, launcher/Core/Rules/ReshadeRules.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/GameProcessConnection.cs, launcher/Core/Connections/ModGameFileConnection.cs, launcher/Core/Connections/ReshadeConnection.cs, launcher/Core/Connections/ReshadeStoreConnection.cs, launcher/Core/Actions/InstallActions.cs, launcher/Core/Actions/ReshadeDownloadActions.cs, launcher/Core/Actions/ReshadeWriteActions.cs
// EDIT HERE: the result keys and the sentences are the constants in SETUP; install, update and adopt are launcher/Core/Actions/ReshadeInstallActions.cs.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

public static class ReshadeActions
{
    public const string ReshadeKey = "reshade";
    public const string RemovedKey = "removed";
    public const string RestoredKey = "restored";
    public const string KeptKey = "kept";
    public const string UpdateCheckKey = "updateCheck";
    private const string UnreadableReading = "unreadable";
    internal const string BusyMessage = "Another ReShade install, update or remove is running; wait for it to finish. Nothing was changed.";
    private const string NotManagedMessage = "The launcher did not install the ReShade in this game folder{0}, so it does not {1} it. Nothing was changed.";
    private const string UserNote = " (it is yours: \"Let the launcher manage ReShade\" backs it up first and takes it over)";
    private const string SettingsMessage = "The launcher's settings.json could not be written. Nothing was changed.";
    internal const string WorkMessage = "The launcher could not make its work folder under reshade\\ in its data folder. Nothing was changed.";
    private const string RecordMessage = "The files were removed, but the launcher's record reshade\\installed.json could not be deleted; see launcher.log.";
    private const string BackupMessage = "The backup of your own d3d9.dll, {0}, is missing or no longer holds the bytes that were backed up, so the launcher cannot put your DLL back. Nothing was changed.";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // reshade-status: {"reshade": ReshadeStatus}. check true reads the newest release first (RESHADE_UNREACHABLE, RESHADE_PACKAGE_INVALID, CANCELLED);
    // false contacts nothing. Never writes the game folder (latest.json is written by a check, a stale record is forgotten: ForgetStaleRecord).
    public static ActionResult Status(ReshadeArguments arguments, CancellationToken cancellation = default)
    {
        ActionResult detected = InstallActions.Detect(arguments.Path);
        if (!detected.Ok)
        {
            return detected;
        }
        var install = (Install)detected.Data![InstallActions.InstallKey]!;
        ForgetStaleRecord(install.Folder);
        (_, ActionResult? failure) = arguments.Check ? ReshadeDownloadActions.FetchRelease(null, cancellation) : (null, null);
        return failure ?? Success(StatusOf(install.Folder));
    }

    // A record for this game folder whose DLL is gone under both names (the user deleted it) is forgotten, under the ReShade lock and only while no
    // operation was interrupted, so a ReShade the user installs there later with the same bytes counts as theirs. Writes only reshade\installed.json
    // in the data folder (an adoption backup stays where it is); logged.
    internal static void ForgetStaleRecord(string installFolder)
    {
        using IDisposable? held = ReshadeStoreConnection.LockOperation();
        ReshadeRecord? record = held is null || ReshadeStoreConnection.JournalExists() ? null : ReshadeStoreConnection.ReadRecord();
        (bool enabled, bool disabled) = ReshadeConnection.Files(installFolder);
        if (record is not null && !enabled && !disabled && IsFor(record, installFolder) && ReshadeStoreConnection.DeleteRecord())
        {
            DataFolderConnection.AppendLogLine($"ReshadeActions.ForgetStaleRecord: the DLL of ReShade {record.Version} is gone from {installFolder}; its record was forgotten{(record.AdoptedBackup is { } kept ? $" (the backup {kept} stays)" : "")}");
        }
    }

    internal static ActionResult Success(ReshadeStatus status) => ActionResult.Success(new Dictionary<string, object?> { [ReshadeKey] = status });

    // What the game folder holds now, from the two DLL names, the record, latest.json, the switch and the journal. Reads only.
    internal static ReshadeStatus StatusOf(string installFolder)
    {
        (bool enabled, bool disabled) = ReshadeConnection.Files(installFolder);
        string? enabledSha256 = enabled ? ReshadeConnection.Sha256Of(installFolder, true) : null;
        string? disabledSha256 = disabled ? ReshadeConnection.Sha256Of(installFolder, false) : null;
        ReshadeRecord? record = ReshadeStoreConnection.ReadRecord();
        ReshadeOwner owner = ReshadeRules.OwnerOf(record, IsFor(record, installFolder), enabledSha256, disabledSha256, ReshadePackageRules.DllPath);
        ReshadeRelease? latest = ReshadeStoreConnection.ReadLatest();
        bool mine = owner == ReshadeOwner.Launcher;
        string? version = mine ? record!.Version : owner == ReshadeOwner.User ? ReshadeConnection.VersionOf(installFolder, enabled) : null;
        IReadOnlyList<string> changed = mine ? ReshadePackageRules.ChangedFiles(record!.Files, Readings(installFolder, record.Files.Select(file => file.Path)), DllPathOf(installFolder)) : [];
        return new ReshadeStatus(installFolder, ReshadeRules.StateOf(enabled, disabled), owner, version, mine ? record!.ShadersCommit : null, latest,
            mine && ReshadeReleaseRules.IsNewer(record, latest), UpdateCheckOn(), changed, ReshadeStoreConnection.JournalExists());
    }

    // Whether the record was written for this game folder (both paths resolved through junctions, case ignored).
    internal static bool IsFor(ReshadeRecord? record, string installFolder) => record is not null
        && string.Equals(FileSystemConnection.FinalPath(record.GameFolder).TrimEnd('\\'), FileSystemConnection.FinalPath(installFolder).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

    // The DLL's real game path now: d3d9.dll, else d3d9.dll.eeh-disabled when only that is there, else d3d9.dll (where an install writes it).
    internal static string DllPathOf(string installFolder)
    {
        (bool enabled, bool disabled) = ReshadeConnection.Files(installFolder);
        return ReshadeConnection.NameOf(enabled || !disabled);
    }

    // Each game path's SHA-256 now (null: absent; "unreadable" for something there that cannot be read, such as a folder, which then counts as
    // changed and is left and named, never written over), keys case ignored; role paths are mapped to the DLL's real name.
    internal static IReadOnlyDictionary<string, string?> Readings(string installFolder, IEnumerable<string> rolePaths)
    {
        string dll = DllPathOf(installFolder);
        var readings = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (string path in rolePaths.Select(path => ReshadePackageRules.ActualPathOf(path, dll)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            (bool present, string? sha256, _, _, _) = ModGameFileConnection.Read(installFolder, path);
            readings[path] = present ? sha256 ?? UnreadableReading : null;
        }
        return readings;
    }

    // The Settings switch "Check for ReShade updates" (null and true are on).
    public static bool UpdateCheckOn() => DataFolderConnection.ReadSettings().ReshadeUpdateCheck != false;

    // The switch written: {"updateCheck"}; on is stored as nothing (the default).
    public static ActionResult SetUpdateCheck(bool on)
    {
        bool written = DataFolderConnection.WriteSettings(DataFolderConnection.ReadSettings() with { ReshadeUpdateCheck = on ? null : false });
        DataFolderConnection.AppendLogLine($"ReshadeActions.SetUpdateCheck: {(on ? "on" : "off")}{(written ? "" : " (not written)")}");
        return written ? ActionResult.Success(new Dictionary<string, object?> { [UpdateCheckKey] = on }) : ActionResult.Failure(ErrorCode.Internal, SettingsMessage);
    }

    // The app's check at start: null, with nothing contacted and nothing written, unless the switch is on, the game folder holds the launcher's own
    // ReShade and a day has passed since the last check; then one read of the newest release and the status ({"reshade"}), or the refusal.
    public static ActionResult? CheckAtStart(string? installFolder, DateTimeOffset now, CancellationToken cancellation = default)
    {
        if (installFolder is null || !UpdateCheckOn() || !FileSystemConnection.FolderExists(installFolder))
        {
            return null;
        }
        ReshadeStatus status = StatusOf(installFolder);
        if (status.Owner != ReshadeOwner.Launcher || !ReshadeReleaseRules.CheckDue(status.Latest, now))
        {
            return null;
        }
        (_, ActionResult? failure) = ReshadeDownloadActions.FetchRelease(null, cancellation);
        DataFolderConnection.AppendLogLine($"ReshadeActions.CheckAtStart: {failure?.Error?.Message ?? "checked"}");
        return failure ?? Success(StatusOf(installFolder));
    }

    // reshade-remove: {"reshade", "removed", "restored", "kept"}. Refusals: INSTALL_NOT_FOUND, OPERATION_IN_PROGRESS, GAME_RUNNING, RESHADE_WRITE_FAILED
    // (an interrupted operation that cannot be undone, or a file that cannot be removed: everything put back), RESHADE_NOT_MANAGED.
    public static ActionResult Remove(ReshadeArguments arguments, Func<string, bool>? gameRunning = null, Action<int>? afterStep = null)
    {
        ActionResult detected = InstallActions.Detect(arguments.Path);
        if (!detected.Ok)
        {
            return detected;
        }
        var install = (Install)detected.Data![InstallActions.InstallKey]!;
        using IDisposable? held = ReshadeStoreConnection.LockOperation();
        if (held is null)
        {
            return ActionResult.Failure(ErrorCode.OperationInProgress, BusyMessage);
        }
        Func<string, bool> running = gameRunning ?? (folder => GameProcessConnection.IsRunningFrom(folder));
        return ReshadeWriteActions.Locked(install, running, null, () => RemoveOwned(install, afterStep));
    }

    // Under every lock: the launcher's files deleted (the adopted user's DLL put back), the journal, then the record deleted.
    private static ActionResult RemoveOwned(Install install, Action<int>? afterStep)
    {
        ReshadeStatus status = StatusOf(install.Folder);
        ReshadeRecord? record = ReshadeStoreConnection.ReadRecord();
        if (status.Owner != ReshadeOwner.Launcher || record is null)
        {
            return NotManaged(status.Owner, "remove");
        }
        string? backup = record.AdoptedBackup is { } name ? ReshadeStoreConnection.AdoptedFileOf(name, ReshadePackageRules.DllPath) : null;
        string? restored = backup is null ? null : FileSystemConnection.Sha256OfFile(backup);
        if (BackupProblem(record, backup, restored) is { } refused)
        {
            return refused;
        }
        (IReadOnlyList<ReshadeJournalEntry> steps, IReadOnlyList<string> kept) = ReshadePackageRules.RemovePlan(record.Files, Readings(install.Folder, record.Files.Select(file => file.Path)), DllPathOf(install.Folder), restored);
        string? work = ReshadeStoreConnection.CreateWork();
        ActionResult? failure = work is null ? ActionResult.Failure(ErrorCode.Internal, WorkMessage) : ReshadeWriteActions.Apply(install, "remove", work, steps, _ => backup!, afterStep);
        if (failure is not null)
        {
            return failure;
        }
        bool done = ReshadeStoreConnection.DeleteJournal() && ReshadeStoreConnection.DeleteRecord();
        ReshadeStoreConnection.RemoveWork(work!);
        DataFolderConnection.AppendLogLine($"ReshadeActions.Remove: {steps.Count} files changed, {kept.Count} left as they are");
        return done ? ActionResult.Success(new Dictionary<string, object?>
        {
            [ReshadeKey] = StatusOf(install.Folder), [RemovedKey] = steps.Where(step => step.Sha256 is null).Select(step => step.Path).ToList(),
            [RestoredKey] = steps.Where(step => step.Sha256 is not null).Select(step => step.Path).ToList(), [KeptKey] = kept,
        }) : ActionResult.Failure(ErrorCode.Internal, RecordMessage);
    }

    // Fix stage, 2026-12-13: an adopted ReShade's backup of the user's DLL must be there and hold the bytes the record names (when it names them),
    // or Remove refuses (RESHADE_WRITE_FAILED naming the backup) instead of deleting the DLL; null when there is no backup to check or it is whole.
    private static ActionResult? BackupProblem(ReshadeRecord record, string? backup, string? restored)
    {
        bool whole = restored is not null && (record.AdoptedDllSha256 is not { } adopted || string.Equals(adopted, restored, StringComparison.OrdinalIgnoreCase));
        return backup is null || whole ? null : ActionResult.Failure(ErrorCode.ReshadeWriteFailed, string.Format(BackupMessage, backup));
    }

    // RESHADE_NOT_MANAGED, saying the ReShade is the user's when it is.
    internal static ActionResult NotManaged(ReshadeOwner owner, string verb) =>
        ActionResult.Failure(ErrorCode.ReshadeNotManaged, string.Format(NotManagedMessage, owner == ReshadeOwner.User ? UserNote : string.Empty, verb));

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Cli/Program.cs and, from the Gameplay and graphics screen and Settings, by the app)
}
