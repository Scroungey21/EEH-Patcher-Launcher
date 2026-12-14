// FILE: launcher/Core/Actions/LauncherUpdateActions.cs
// WHAT: The launcher's own updates (2026-12-13; CLI update-status, update-check and update-go-back, plus the app-only CheckAtStart, StartApply and the Settings switch "Check for launcher updates"): the status of a launcher folder (its version, whether it came from a release ZIP, the newest release found and whether it is later, the older version kept for "Go back", how the last swap ended, an interrupted swap), the newest release read on request, the daily check at start (at most once a day, only while the switch is on, a failure quiet), the refusals before a download or swap (not from a release ZIP, the folder cannot be written, the game runs), and the start of the updater: the incoming release's own eeh-core.exe, started from its own folder outside the launcher's job, which waits for the launcher to exit and swaps (launcher/Core/Actions/LauncherApplyActions.cs).
// ROLE: Actions
// TALKS TO: launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/LauncherApplyArguments.cs, launcher/Core/Shapes/LauncherManifest.cs, launcher/Core/Shapes/LauncherRelease.cs, launcher/Core/Shapes/LauncherSwapJournal.cs, launcher/Core/Shapes/LauncherUpdateArguments.cs, launcher/Core/Shapes/LauncherUpdateOutcome.cs, launcher/Core/Shapes/LauncherUpdateStatus.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Rules/LauncherReleaseRules.cs, launcher/Core/Rules/LauncherSwapRules.cs, launcher/Core/Rules/LauncherVersionRules.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/ExplorerConnection.cs, launcher/Core/Connections/LauncherInstallConnection.cs, launcher/Core/Connections/LauncherUpdateSourceConnection.cs, launcher/Core/Connections/LauncherUpdateStoreConnection.cs, launcher/Core/Actions/HealthActions.cs, launcher/Core/Actions/LauncherDownloadActions.cs
// EDIT HERE: the result keys and sentences are the constants in SETUP; the download is LauncherDownloadActions, the swap LauncherApplyActions.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json;
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

public static class LauncherUpdateActions
{
    public const string UpdateKey = "update";
    public const string UpdateCheckKey = "updateCheck";
    public const string AutoInstallKey = "autoInstall";
    public const string StartedKey = "started";
    public const string ApplyCommand = "update-apply";
    // What SHA256SUMS.txt proves, for the sheet before a download.
    public const string Integrity = LauncherReleaseRules.Integrity;
    private const string Ending = "Nothing was changed.";
    private const string NotManagedMessage = "This launcher was not installed from a release ZIP (its folder has no eeh-launcher-files.json), so it does not replace its own files. Download the new release from the release page. " + Ending;
    private const string NotWritableMessage = "The launcher's folder {0} cannot be written, so it cannot update itself there. Download the new release from the release page, or move the launcher to a folder you can write. " + Ending;
    private const string SettingsMessage = "The setting could not be saved in the launcher's data folder.";
    private const string NoGoBackMessage = "There is no older launcher version kept to go back to. " + Ending;
    private const string SourceMessage = "The release folder {0} is not whole: {1} " + Ending;
    private const string StartMessage = "The updater {0} could not be started. " + Ending;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The launcher folder an argument names (made absolute), or the folder this program runs from.
    internal static string InstallOf(string? install) => LauncherInstallConnection.FullFolderOf(install) ?? LauncherInstallConnection.RunningFolder;

    // The version a launcher folder holds: its release manifest's, else this program's own.
    internal static string VersionOf(string install)
    {
        string? listed = LauncherInstallConnection.ReadManifest(install).Manifest?.Version;
        return LauncherVersionRules.Parse(listed).Version is { } version ? LauncherVersionRules.TextOf(version) : HealthActions.CoreVersion;
    }

    internal static bool IsManaged(string install) => LauncherInstallConnection.ReadManifest(install).Manifest is not null;

    public static bool UpdateCheckOn() => DataFolderConnection.ReadSettings().LauncherUpdateCheck != false;

    // The Settings switch "Install launcher updates automatically" (null and true are on).
    public static bool AutoInstallOn() => DataFolderConnection.ReadSettings().LauncherAutoInstall != false;

    // The status of a launcher folder (never contacts anything).
    internal static LauncherUpdateStatus StatusOf(string install)
    {
        string version = VersionOf(install);
        LauncherRelease? latest = LauncherUpdateStoreConnection.ReadLatest();
        LauncherUpdateOutcome? outcome = LauncherUpdateStoreConnection.ReadOutcome();
        return new LauncherUpdateStatus(version, install, IsManaged(install), latest, LauncherReleaseRules.IsNewer(version, latest), UpdateCheckOn(),
            GoBackFolder(version) is null ? null : outcome!.From, outcome, LauncherUpdateStoreConnection.JournalExists(), LauncherUpdateSourceConnection.PageAddress.AbsoluteUri,
            ReadyVersionOf(version), AutoInstallOn());
    }

    // The kept previous version's folder, when the last swap worked, kept an older version, and that folder still holds it whole; else null.
    internal static string? GoBackFolder(string currentVersion)
    {
        LauncherUpdateOutcome? outcome = LauncherUpdateStoreConnection.ReadOutcome();
        if (outcome is not { Ok: true, Previous: not null } || !LauncherVersionRules.IsLater(currentVersion, outcome.From))
        {
            return null;
        }
        string folder = LauncherUpdateStoreConnection.PreviousPathOf(outcome.Previous);
        return SourceProblem(folder, outcome.From) is null ? folder : null;
    }

    // Why a release folder (staged or kept) cannot be swapped in: its manifest missing, for another version, or not matching its files; or null.
    internal static string? SourceProblem(string folder, string? expectedVersion)
    {
        LauncherManifest? manifest = LauncherInstallConnection.FolderExists(folder) ? LauncherInstallConnection.ReadManifest(folder).Manifest : null;
        string? problem = manifest is null ? $"{LauncherManifest.FileName} is missing or unreadable."
            : LauncherSwapRules.ManifestProblem(manifest, expectedVersion, LauncherInstallConnection.Readings(folder, manifest.Files.Select(file => file.Path)));
        return problem;
    }

    // update-status: {"update"}.
    public static ActionResult Status(LauncherUpdateArguments arguments) =>
        ActionResult.Success(new Dictionary<string, object?> { [UpdateKey] = StatusOf(InstallOf(arguments.LauncherFolder)) });

    // update-check (and Settings' Check now): one read of the release list, then {"update"}; UPDATE_UNREACHABLE, UPDATE_INVALID or CANCELLED.
    public static ActionResult Check(LauncherUpdateArguments arguments, IProgress<ProgressLine>? progress = null, CancellationToken cancellation = default)
    {
        (_, ActionResult? failure) = LauncherDownloadActions.FetchRelease(progress, cancellation);
        return failure ?? Status(arguments);
    }

    // The app's check at start: null (nothing contacted, nothing written) unless the switch is on and the daily check is due; then one read and the
    // status, or null after a failure (logged; a missing repository or a rate limit is not worth a message at start). With "Install launcher updates
    // automatically" on, a newer release is downloaded and staged right away (AutoDownload). install is for tests (else the running folder).
    public static LauncherUpdateStatus? CheckAtStart(DateTimeOffset now, CancellationToken cancellation = default, string? install = null)
    {
        if (!UpdateCheckOn() || !LauncherReleaseRules.CheckDue(LauncherUpdateStoreConnection.ReadLatest(), LauncherUpdateStoreConnection.ReadChecked(), now))
        {
            return null;
        }
        (LauncherRelease? release, ActionResult? failure) = LauncherDownloadActions.FetchRelease(null, cancellation);
        DataFolderConnection.AppendLogLine($"LauncherUpdateActions.CheckAtStart: {(failure is null ? "checked" : $"not checked: {failure.Error?.Message}")}");
        string folder = InstallOf(install);
        if (release is not null)
        {
            AutoDownload(folder, release, cancellation);
        }
        return failure is null ? StatusOf(folder) : null;
    }

    // The automatic half of an update (fix stage, 2026-12-13): with the switch on, a release later than this launcher, a folder installed from a
    // release ZIP that can be written and no game running, the release is downloaded, checked against SHA256SUMS.txt and staged; logged either way.
    private static void AutoDownload(string install, LauncherRelease release, CancellationToken cancellation)
    {
        if (!AutoInstallOn() || !LauncherReleaseRules.IsNewer(VersionOf(install), release) || RefusalOf(install) is not null)
        {
            return;
        }
        ActionResult result = LauncherDownloadActions.DownloadRelease(install, release, null, cancellation);
        DataFolderConnection.AppendLogLine($"LauncherUpdateActions.AutoDownload: {release.Version}: {(result.Ok ? "staged; it is swapped in when the launcher closes" : result.Error?.Message)}");
    }

    // The automatic install when the app closes (fix stage, 2026-12-13, "swap on restart"; the app calls it only when it did not start an updater
    // itself): with the switch on, a staged
    // release later than this launcher gets its updater started (it waits for this process to exit, swaps, and does not start the launcher); the
    // next start is the new version. True when it started; refusals (the game runs, the folder cannot be written) are only logged.
    public static bool InstallAtExit(int pid, string? install = null)
    {
        string folder = InstallOf(install);
        LauncherRelease? latest = LauncherUpdateStoreConnection.ReadLatest();
        if (!AutoInstallOn() || !LauncherReleaseRules.IsNewer(VersionOf(folder), latest) || ReadyFolder(latest!.Version) is not { } ready)
        {
            return false;
        }
        ActionResult started = StartApply(folder, ready, pid, restart: false);
        DataFolderConnection.AppendLogLine($"LauncherUpdateActions.InstallAtExit: {latest.Version}: {(started.Ok ? "the updater swaps the files once the launcher has closed" : started.Error?.Message)}");
        return started.Ok;
    }

    // The app's start (fix stage, 2026-12-13): swap.json naming this launcher's folder means an update was interrupted here. Unless an updater still
    // runs (the update lock is held) or a recovery already ended without putting everything back (outcome.json newer than the journal), the
    // journal's release folder's own eeh-core.exe starts in update-apply's recover-only mode: it waits for this app to close, puts the old files back
    // and starts the launcher again. True when it started (the caller then closes at once).
    public static bool RecoverAtStart(int pid, string? install = null)
    {
        string folder = InstallOf(install);
        LauncherSwapJournal? journal = LauncherUpdateStoreConnection.ReadJournal();
        bool tried = journal is not null && LauncherUpdateStoreConnection.ReadOutcome() is { } last && last.FinishedUtc >= journal.StartedUtc;
        if (journal is null || tried || !string.Equals(LauncherInstallConnection.FullFolderOf(journal.LauncherFolder), folder, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }
        using (IDisposable? held = LauncherUpdateStoreConnection.LockOperation())
        {
            if (held is null)
            {
                return false;
            }
        }
        string arguments = JsonSerializer.Serialize(new LauncherApplyArguments(folder, journal.Source, pid, Restart: true, RecoverOnly: true));
        bool started = LauncherInstallConnection.Start(LauncherInstallConnection.ProgramIn(journal.Source, LauncherSwapRules.CoreProgram), [ApplyCommand, "--json-args", arguments], journal.Source);
        DataFolderConnection.AppendLogLine($"LauncherUpdateActions.RecoverAtStart: an interrupted update in {folder}: {(started ? "its updater puts the old files back" : "its updater could not be started")}");
        return started;
    }

    // "Install launcher updates automatically" written: {"autoInstall"}; on is stored as nothing (the default).
    public static ActionResult SetAutoInstall(bool on)
    {
        bool written = DataFolderConnection.WriteSettings(DataFolderConnection.ReadSettings() with { LauncherAutoInstall = on ? null : false });
        DataFolderConnection.AppendLogLine($"LauncherUpdateActions.SetAutoInstall: {(on ? "on" : "off")}{(written ? "" : " (not written)")}");
        return written ? ActionResult.Success(new Dictionary<string, object?> { [AutoInstallKey] = on }) : ActionResult.Failure(ErrorCode.Internal, SettingsMessage);
    }

    // The switch written: {"updateCheck"}; on is stored as nothing (the default).
    public static ActionResult SetUpdateCheck(bool on)
    {
        bool written = DataFolderConnection.WriteSettings(DataFolderConnection.ReadSettings() with { LauncherUpdateCheck = on ? null : false });
        DataFolderConnection.AppendLogLine($"LauncherUpdateActions.SetUpdateCheck: {(on ? "on" : "off")}{(written ? "" : " (not written)")}");
        return written ? ActionResult.Success(new Dictionary<string, object?> { [UpdateCheckKey] = on }) : ActionResult.Failure(ErrorCode.Internal, SettingsMessage);
    }

    // Opens the launcher's release page in the default browser.
    public static bool OpenReleasePage() => ExplorerConnection.OpenLauncherReleasePage();

    // Why a launcher folder may not be updated or swapped now (UPDATE_NOT_MANAGED, UPDATE_FOLDER_NOT_WRITABLE, GAME_RUNNING), or null.
    internal static ActionResult? RefusalOf(string install)
    {
        if (!IsManaged(install))
        {
            return ActionResult.Failure(ErrorCode.UpdateNotManaged, NotManagedMessage);
        }
        return !LauncherInstallConnection.IsWritable(install) ? ActionResult.Failure(ErrorCode.UpdateFolderNotWritable, string.Format(NotWritableMessage, install))
            : LauncherDownloadActions.GameRefusal();
    }

    // The folders a sweep keeps: the kept previous version the last swap names, and (fix stage, 2026-12-13) the set-aside and release folders an
    // interrupted swap's journal names, which are what puts the old files back.
    internal static IReadOnlyCollection<string> KeptFolders()
    {
        string? previous = LauncherUpdateStoreConnection.ReadOutcome()?.Previous;
        LauncherSwapJournal? journal = LauncherUpdateStoreConnection.ReadJournal();
        IEnumerable<string> kept = previous is null ? [] : [LauncherUpdateStoreConnection.PreviousPathOf(previous)];
        return [.. kept, .. journal is null ? [] : new[] { journal.Aside, journal.Source }];
    }

    // The newest whole staged folder of a version (its manifest names that version and every file holds its listed bytes), or null.
    internal static string? ReadyFolder(string version) => LauncherUpdateStoreConnection.StagedFolders().Reverse()
        .FirstOrDefault(folder => LauncherInstallConnection.ReadManifest(folder).Manifest?.Version == version && SourceProblem(folder, version) is null);

    // The version of a staged folder that is later than this launcher (its manifest only, no hashing: for the status line), or null.
    private static string? ReadyVersionOf(string currentVersion) => LauncherUpdateStoreConnection.StagedFolders()
        .Select(folder => LauncherInstallConnection.ReadManifest(folder).Manifest?.Version).OfType<string>()
        .Where(version => LauncherVersionRules.IsLater(version, currentVersion)).Aggregate((string?)null, (best, version) => best is null || LauncherVersionRules.IsLater(version, best) ? version : best);

    // Starts the updater for a release folder: <source>\eeh-core.exe update-apply, from that folder, outside the launcher's job; it waits for pid
    // (the caller, which then closes) and swaps. {"started": source}, or a refusal; the caller closes only after success.
    public static ActionResult StartApply(string? install, string source, int? pid, bool restart)
    {
        string folder = InstallOf(install);
        ActionResult? refused = RefusalOf(folder);
        string? whole = refused is null ? SourceProblem(source, null) : null;
        if (refused is not null || whole is not null)
        {
            return refused ?? ActionResult.Failure(ErrorCode.UpdateInvalid, string.Format(SourceMessage, source, whole));
        }
        string arguments = JsonSerializer.Serialize(new LauncherApplyArguments(folder, source, pid, restart));
        string program = LauncherInstallConnection.ProgramIn(source, LauncherSwapRules.CoreProgram);
        bool started = LauncherInstallConnection.Start(program, [ApplyCommand, "--json-args", arguments], source);
        return started ? ActionResult.Success(new Dictionary<string, object?> { [StartedKey] = source }) : ActionResult.Failure(ErrorCode.UpdateApplyFailed, string.Format(StartMessage, program));
    }

    // update-go-back (and Settings' "Go back to <version>"): {"update"} and, with confirm, the updater started for the kept older version. pid is the
    // launcher that closes afterwards (null from the CLI).
    public static ActionResult GoBack(LauncherUpdateArguments arguments, int? pid = null)
    {
        string install = InstallOf(arguments.LauncherFolder);
        string? folder = GoBackFolder(VersionOf(install));
        if (folder is null)
        {
            return ActionResult.Failure(ErrorCode.NotFound, NoGoBackMessage);
        }
        return arguments.Confirm ? StartApply(install, folder, pid, arguments.Restart) : Status(arguments);
    }

    // The id of this program's own process (the app passes it to StartApply and GoBack).
    public static int OwnProcessId => LauncherInstallConnection.OwnProcessId;

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Cli/Program.cs, the app's start (CheckAtStart) and Settings)
}
