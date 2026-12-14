// FILE: launcher/Core/Actions/ReshadeInstallActions.cs
// WHAT: Install, update and adopt of the optional ReShade add-on (2026-12-13; CLI reshade-install, reshade-update, reshade-adopt), each in two calls: first the preview (sources, size limits, "not affiliated", "no checksums"; nothing contacted), then, confirmed, the newest release read, both files downloaded and unpacked into a work folder outside the game locks, and under the locks (game not running, the install's lock Play holds, the mods lock) the plan written through the journal and the game-file gate, rolled back on any failure, and the record written. Install refuses a ReShade the user installed (RESHADE_USER_INSTALLED); update needs the launcher's own (RESHADE_NOT_MANAGED); adopt takes over the user's own only after their files are copied to backups\reshade-adopted\ and checked, replaces only the DLL and adds missing shaders. A file the launcher did not write is never overwritten (except the adopted DLL) and never claimed.
// ROLE: Actions
// TALKS TO: launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/Install.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Shapes/ReshadeArguments.cs, launcher/Core/Shapes/ReshadeDownload.cs, launcher/Core/Shapes/ReshadeFile.cs, launcher/Core/Shapes/ReshadeJournalEntry.cs, launcher/Core/Shapes/ReshadeOwner.cs, launcher/Core/Shapes/ReshadePreview.cs, launcher/Core/Shapes/ReshadeRecord.cs, launcher/Core/Shapes/ReshadeRelease.cs, launcher/Core/Shapes/ReshadeStatus.cs, launcher/Core/Rules/ReshadePackageRules.cs, launcher/Core/Rules/ReshadeReleaseRules.cs, launcher/Core/Rules/ReshadeRules.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/GameProcessConnection.cs, launcher/Core/Connections/ModGameFileConnection.cs, launcher/Core/Connections/ReshadeConnection.cs, launcher/Core/Connections/ReshadeSourceConnection.cs, launcher/Core/Connections/ReshadeStoreConnection.cs, launcher/Core/Actions/InstallActions.cs, launcher/Core/Actions/ReshadeActions.cs, launcher/Core/Actions/ReshadeDownloadActions.cs, launcher/Core/Actions/ReshadeWriteActions.cs, launcher/Core/Actions/PatchWriteActions.cs
// EDIT HERE: the operation words, keys, step and sentences are the constants in SETUP; the order is Run (refusals, preview, release, downloads) then Write (refusals again, backup, plan, apply, record).

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

public static class ReshadeInstallActions
{
    public const string InstallOperation = "install";
    public const string UpdateOperation = "update";
    public const string AdoptOperation = "adopt";
    public const string PreviewKey = "preview";
    public const string ConfirmedKey = "confirmed";
    public const string WrittenKey = "written";
    public const string BackupKey = "backup";
    public const string UpToDateKey = "upToDate";
    public const string WritingStep = "writing";
    public const string CheckingStep = ReshadeDownloadActions.CheckingStep;
    public const string DownloadingStep = ReshadeDownloadActions.DownloadingStep;
    public const string ExtractingStep = ReshadeDownloadActions.ExtractingStep;
    private const string AlreadyMessage = "The launcher already installed ReShade in this game folder; use Update. Nothing was changed.";
    private const string UserMessage = "This game folder already holds a ReShade the launcher did not install (installed by you). The launcher leaves it alone; \"Let the launcher manage ReShade\" backs it up first and takes it over. Nothing was changed.";
    private const string ManagedMessage = "The launcher already manages the ReShade in this game folder. Nothing was changed.";
    private const string BackupMessage = "Your ReShade files could not be backed up (or did not read back with the same bytes) in {0}. Nothing was changed.";
    private const string RecordMessage = "The files were written, but the launcher's record could not be; everything was put back as it was. See launcher.log.";
    private const string NotInstalledMessage = "There is no ReShade in this game folder to manage; Install ReShade adds one. Nothing was changed.";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // reshade-install. confirm false: {"preview", "confirmed": false, "reshade"}; confirm true: {"reshade", "written", "kept", "confirmed": true}.
    public static ActionResult Install(ReshadeArguments arguments, IProgress<ProgressLine>? progress, CancellationToken cancellation = default,
        Func<string, bool>? gameRunning = null, Action<int>? afterStep = null) => Run(InstallOperation, arguments, progress, cancellation, gameRunning, afterStep);

    // reshade-update: as install; {"upToDate": true} (nothing downloaded but the two small reads) when the newest is what the launcher installed.
    public static ActionResult Update(ReshadeArguments arguments, IProgress<ProgressLine>? progress, CancellationToken cancellation = default,
        Func<string, bool>? gameRunning = null, Action<int>? afterStep = null) => Run(UpdateOperation, arguments, progress, cancellation, gameRunning, afterStep);

    // reshade-adopt: as install, plus "backup" (the backups\reshade-adopted\ folder name of the user's files).
    public static ActionResult Adopt(ReshadeArguments arguments, IProgress<ProgressLine>? progress, CancellationToken cancellation = default,
        Func<string, bool>? gameRunning = null, Action<int>? afterStep = null) => Run(AdoptOperation, arguments, progress, cancellation, gameRunning, afterStep);

    // Refusals in order: INSTALL_NOT_FOUND, OPERATION_IN_PROGRESS (another ReShade operation), the operation's own (Refusal), GAME_RUNNING before a
    // confirmed download (checked again before the write); then the preview, or the
    // release, the downloads (RESHADE_UNREACHABLE, RESHADE_PACKAGE_INVALID, DISK_FULL, CANCELLED) and the write. The work folder goes unless a journal still needs it.
    private static ActionResult Run(string operation, ReshadeArguments arguments, IProgress<ProgressLine>? progress, CancellationToken cancellation,
        Func<string, bool>? gameRunning, Action<int>? afterStep)
    {
        ActionResult detected = InstallActions.Detect(arguments.Path);
        if (!detected.Ok)
        {
            return detected;
        }
        var install = (Install)detected.Data![InstallActions.InstallKey]!;
        Func<string, bool> running = gameRunning ?? (folder => GameProcessConnection.IsRunningFrom(folder));
        using IDisposable? held = ReshadeStoreConnection.LockOperation();
        ActionResult? refused = held is null ? ActionResult.Failure(ErrorCode.OperationInProgress, ReshadeActions.BusyMessage) : Refusal(operation, ReshadeActions.StatusOf(install.Folder))
            ?? (arguments.Confirm && running(install.Folder) ? PatchWriteActions.GameRunningFailure(install) : null);
        string? work = refused is null && arguments.Confirm ? ReshadeStoreConnection.CreateWork() : null;
        if (work is null)
        {
            return refused ?? (arguments.Confirm ? ActionResult.Failure(ErrorCode.Internal, ReshadeActions.WorkMessage) : Preview(operation, install.Folder));
        }
        try
        {
            return Fetched(operation, install, work, progress, cancellation, running, afterStep);
        }
        finally
        {
            if (!ReshadeStoreConnection.JournalExists())
            {
                ReshadeStoreConnection.RemoveWork(work);
            }
        }
    }

    // The release and the downloads, then the write under the locks; update stops early when nothing is newer.
    private static ActionResult Fetched(string operation, Install install, string work, IProgress<ProgressLine>? progress, CancellationToken cancellation,
        Func<string, bool> running, Action<int>? afterStep)
    {
        (ReshadeRelease? release, ActionResult? unreleased) = ReshadeDownloadActions.FetchRelease(progress, cancellation);
        if (release is null)
        {
            return unreleased!;
        }
        if (operation == UpdateOperation && !ReshadeReleaseRules.IsNewer(ReshadeStoreConnection.ReadRecord(), release))
        {
            return ActionResult.Success(new Dictionary<string, object?> { [ReshadeActions.ReshadeKey] = ReshadeActions.StatusOf(install.Folder), [UpToDateKey] = true, [ConfirmedKey] = true });
        }
        (ReshadeDownload? download, ActionResult? failed) = ReshadeDownloadActions.Download(work, release, progress, cancellation);
        if (download is null)
        {
            return failed!;
        }
        return ReshadeWriteActions.Locked(install, running, work, () => Write(operation, install, work, release, download, progress, afterStep));
    }

    // Each operation's refusal from the status, or null: a conflict (both DLL names), install over any DLL, update or adopt of what it may not touch.
    private static ActionResult? Refusal(string operation, ReshadeStatus status)
    {
        if (ReshadeRules.Refusal(status.State) is { } refused && refused.Code == ErrorCode.ReshadeConflict)
        {
            return ActionResult.Failure(refused.Code, refused.Message);
        }
        return (operation, status.Owner) switch
        {
            (InstallOperation, ReshadeOwner.Launcher) => ActionResult.Failure(ErrorCode.InvalidArgument, AlreadyMessage),
            (InstallOperation, ReshadeOwner.User) => ActionResult.Failure(ErrorCode.ReshadeUserInstalled, UserMessage),
            (UpdateOperation, not ReshadeOwner.Launcher) => ReshadeActions.NotManaged(status.Owner, UpdateOperation),
            (AdoptOperation, ReshadeOwner.Launcher) => ActionResult.Failure(ErrorCode.InvalidArgument, ManagedMessage),
            (AdoptOperation, ReshadeOwner.None) => ActionResult.Failure(ErrorCode.ReshadeNotInstalled, NotInstalledMessage),
            _ => null,
        };
    }

    // The confirm-false answer: what would be contacted and the most it would download, with both notices; nothing contacted.
    private static ActionResult Preview(string operation, string installFolder)
    {
        var preview = new ReshadePreview(operation, ReshadeSourceConnection.PageAddress.AbsoluteUri, ReshadeSourceConnection.SetupFolder.AbsoluteUri + ReshadeReleaseRules.SetupFileName("<version>"),
            ReshadeSourceConnection.ArchiveAddress.AbsoluteUri, ReshadeReleaseRules.SetupLimitBytes, ReshadeReleaseRules.ShadersLimitBytes,
            ReshadeReleaseRules.Affiliation, ReshadeReleaseRules.Checksums);
        return ActionResult.Success(new Dictionary<string, object?> { [PreviewKey] = preview, [ConfirmedKey] = false, [ReshadeActions.ReshadeKey] = ReshadeActions.StatusOf(installFolder) });
    }

    // Under every lock: the refusal checked again (the folder may have changed during the downloads), the adoption backup, the plan, the write, the record.
    private static ActionResult Write(string operation, Install install, string work, ReshadeRelease release, ReshadeDownload download,
        IProgress<ProgressLine>? progress, Action<int>? afterStep)
    {
        ReshadeStatus status = ReshadeActions.StatusOf(install.Folder);
        if (Refusal(operation, status) is { } refused)
        {
            return refused;
        }
        ReshadeRecord? record = operation == UpdateOperation ? ReshadeStoreConnection.ReadRecord() : null;
        (string? backup, string? backupDll, ActionResult? notBacked) = operation == AdoptOperation ? BackUpUserFiles(install.Folder) : (record?.AdoptedBackup, record?.AdoptedDllSha256, null);
        if (notBacked is not null)
        {
            return notBacked;
        }
        string dll = ReshadeActions.DllPathOf(install.Folder);
        IEnumerable<string> paths = download.Files.Select(file => file.Path).Concat(record?.Files.Select(file => file.Path) ?? []);
        (IReadOnlyList<ReshadeJournalEntry> steps, IReadOnlyList<ReshadeFile> files, IReadOnlyList<string> kept) =
            ReshadePackageRules.InstallPlan(download.Files, ReshadeActions.Readings(install.Folder, paths), record?.Files ?? [], dll, operation == AdoptOperation);
        progress?.Report(new ProgressLine(WritingStep, 0, steps.Count));
        string SourceOf(string path) => download.Sources[string.Equals(path, dll, StringComparison.OrdinalIgnoreCase) ? ReshadePackageRules.DllPath : path];
        ActionResult? failure = ReshadeWriteActions.Apply(install, operation, work, steps, SourceOf, afterStep);
        progress?.Report(new ProgressLine(WritingStep, steps.Count, steps.Count));
        var written = new ReshadeRecord(install.Folder, release.Version, release.ShadersCommit, DateTimeOffset.UtcNow, download.SetupAddress, download.SetupSha256,
            download.ShadersAddress, download.ShadersSha256, files, backup, backupDll);
        return failure ?? Recorded(install, written, steps, kept);
    }

    // The record written, then the journal deleted; a record that cannot be written rolls everything back (RESHADE_WRITE_FAILED).
    private static ActionResult Recorded(Install install, ReshadeRecord record, IReadOnlyList<ReshadeJournalEntry> steps, IReadOnlyList<string> kept)
    {
        if (!ReshadeStoreConnection.WriteRecord(record))
        {
            ActionResult? undone = ReshadeWriteActions.Recover(null);
            return undone ?? ActionResult.Failure(ErrorCode.ReshadeWriteFailed, RecordMessage);
        }
        ReshadeStoreConnection.DeleteJournal();
        DataFolderConnection.AppendLogLine($"ReshadeInstallActions: ReShade {record.Version} (shaders {record.ShadersCommit}) in {install.Folder}: {steps.Count} files changed, {kept.Count} left as they are");
        return ActionResult.Success(new Dictionary<string, object?>
        {
            [ReshadeActions.ReshadeKey] = ReshadeActions.StatusOf(install.Folder), [WrittenKey] = steps.Where(step => step.Sha256 is not null).Select(step => step.Path).ToList(),
            [ReshadeActions.RemovedKey] = steps.Where(step => step.Sha256 is null).Select(step => step.Path).ToList(), [ReshadeActions.KeptKey] = kept,
            [BackupKey] = record.AdoptedBackup, [ConfirmedKey] = true,
        });
    }

    // Adopt's backup of the user's ReShade: the DLL (as d3d9.dll, whatever its name now), ReShade.ini, ReShadePreset.ini and every file under
    // reshade-shaders\, each copied, hashed and compared with the game file read again. The folder's name and the DLL's SHA-256 (kept in the record so
    // Remove can check the backup), or RESHADE_WRITE_FAILED (nothing changed).
    private static (string? Name, string? DllSha256, ActionResult? Failure) BackUpUserFiles(string installFolder)
    {
        (string Name, string Path)? folder = ReshadeStoreConnection.CreateAdoptedBackup();
        if (folder is null)
        {
            return (null, null, ActionResult.Failure(ErrorCode.ReshadeWriteFailed, string.Format(BackupMessage, ReshadeStoreConnection.AdoptedFolder)));
        }
        string dll = ReshadeActions.DllPathOf(installFolder);
        IReadOnlyList<(string Game, string Kept)> files = [(dll, ReshadePackageRules.DllPath), .. new[] { ReshadePackageRules.SettingsPath, ReshadePackageRules.PresetPath }
            .Where(path => FileSystemConnection.Exists(ModGameFileConnection.FullPathOf(installFolder, path))).Select(path => (path, path)),
            .. ReshadeConnection.ShaderFiles(installFolder).Select(path => (path, path))];
        string? dllSha256 = null;
        foreach ((string game, string kept) in files)
        {
            string? destination = ReshadeStoreConnection.BackupPathOf(folder.Value.Path, kept);
            string? sha256 = destination is null ? null : ReshadeStoreConnection.KeepGameFile(installFolder, game, destination);
            if (sha256 is null || !string.Equals(sha256, FileSystemConnection.Sha256OfFile(ModGameFileConnection.FullPathOf(installFolder, game)), StringComparison.OrdinalIgnoreCase))
            {
                return (null, null, ActionResult.Failure(ErrorCode.ReshadeWriteFailed, string.Format(BackupMessage, folder.Value.Path)));
            }
            dllSha256 ??= sha256;
        }
        DataFolderConnection.AppendLogLine($"ReshadeInstallActions.BackUpUserFiles: {files.Count} files of the user's ReShade kept in {folder.Value.Path}");
        return (folder.Value.Name, dllSha256, null);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Cli/Program.cs and, from the Gameplay and graphics screen, by the app)
}
