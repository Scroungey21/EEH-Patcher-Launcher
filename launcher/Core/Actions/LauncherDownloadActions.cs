// FILE: launcher/Core/Actions/LauncherDownloadActions.cs
// WHAT: The network side of the launcher's own updates (2026-12-13; CLI update-download, and the release read that update-check and the app's daily check use): the newest release from GitHub's list of this project's releases (kept in updates\latest.json), and a download: SHA256SUMS.txt read, the ZIP streamed into a download folder with its SHA-256 computed while writing and refused unless it equals the sums' line, then the ZIP checked as a whole (ZipArchiveRules) and only the files its release manifest lists extracted into updates\staging\<version>-<stamp>.partial, checked against the manifest and renamed whole. Never while the game runs, never when the launcher's folder cannot be written or holds no release manifest. Nothing here touches the launcher's folder.
// ROLE: Actions
// TALKS TO: launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ArchiveEntry.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/LauncherFile.cs, launcher/Core/Shapes/LauncherManifest.cs, launcher/Core/Shapes/LauncherRelease.cs, launcher/Core/Shapes/LauncherUpdateArguments.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Shapes/TransferOutcome.cs, launcher/Core/Rules/LauncherReleaseRules.cs, launcher/Core/Rules/LauncherSwapRules.cs, launcher/Core/Rules/ZipArchiveRules.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/GameProcessConnection.cs, launcher/Core/Connections/LauncherInstallConnection.cs, launcher/Core/Connections/LauncherUpdateSourceConnection.cs, launcher/Core/Connections/LauncherUpdateStoreConnection.cs, launcher/Core/Connections/RepositoryConnection.cs, launcher/Core/Connections/ZipArchiveConnection.cs, launcher/Core/Actions/LauncherUpdateActions.cs
// EDIT HERE: the progress steps, result keys and sentences are the constants in SETUP; the limits and asset names are LauncherReleaseRules.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

public static class LauncherDownloadActions
{
    public const string CheckingStep = "checking";
    public const string DownloadingStep = "downloading";
    public const string ExtractingStep = "extracting";
    public const string StagedKey = "staged";
    public const string ConfirmedKey = "confirmed";
    public const string UpToDateKey = "upToDate";
    public const string IntegrityKey = "integrity";
    private const int ManifestLimitBytes = 4 * 1024 * 1024;
    private const long ProgressBytes = 1024 * 1024;
    private const string Ending = "Nothing was changed.";
    private const string UnreachableMessage = "{0} " + Ending;
    private const string TooLargeMessage = "{0} sent more than {1} bytes, which the launcher refuses. " + Ending;
    private const string StoppedMessage = "The download was stopped. " + Ending;
    private const string DiskFullMessage = "The disk of the launcher's data folder filled up during the download. " + Ending;
    private const string MismatchMessage = "The downloaded {0} has the SHA-256 {1}, but SHA256SUMS.txt gives {2}; it was deleted. " + Ending;
    private const string ArchiveMessage = "The release ZIP could not be read: {0}. " + Ending;
    private const string ManifestMessage = "The release ZIP cannot be used: {0} " + Ending;
    private const string WorkMessage = "The launcher could not write in its data folder's updates\\ folder. " + Ending;
    private const string GameMessage = "The game is running. Update the launcher after the game is closed. " + Ending;
    private const string BusyMessage = "Another launcher download or swap is running; wait for it to finish. " + Ending;
    private const string InterruptedMessage = "An earlier launcher update was interrupted. Close and start the launcher again: it puts the old files back first. " + Ending;
    private const string SizeMessage = "The release ZIP's entry {0} is {1} bytes, but the release manifest lists {2}. " + Ending;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The newest usable release now, kept in updates\latest.json; (null, null) when the project has none yet. UPDATE_UNREACHABLE, UPDATE_INVALID or
    // CANCELLED otherwise. Writes nothing when the read fails.
    internal static (LauncherRelease? Release, ActionResult? Failure) FetchRelease(IProgress<ProgressLine>? progress, CancellationToken cancellation)
    {
        progress?.Report(new ProgressLine(CheckingStep, 0, 1));
        Uri address = LauncherUpdateSourceConnection.ListAddress;
        (byte[]? bytes, ActionResult? failure) = Fetch(address, LauncherReleaseRules.ListLimitBytes, cancellation);
        if (bytes is null)
        {
            return (null, failure);
        }
        (LauncherRelease? release, string? problem) = LauncherReleaseRules.NewestOf(bytes, DateTimeOffset.UtcNow);
        if (problem is not null)
        {
            return (null, ActionResult.Failure(ErrorCode.UpdateInvalid, problem));
        }
        bool kept = release is not null && LauncherUpdateStoreConnection.WriteLatest(release);
        LauncherUpdateStoreConnection.WriteChecked(DateTimeOffset.UtcNow);
        DataFolderConnection.AppendLogLine($"LauncherDownloadActions.FetchRelease: {(release is null ? "no release yet" : $"{release.Tag}{(kept ? "" : " (latest.json not written)")}")}");
        progress?.Report(new ProgressLine(CheckingStep, 1, 1));
        return (release, null);
    }

    // One small read (the release list or SHA256SUMS.txt) with its limit: the bytes, or UPDATE_UNREACHABLE (more than the limit counts) or CANCELLED.
    private static (byte[]? Bytes, ActionResult? Failure) Fetch(Uri address, int limit, CancellationToken cancellation)
    {
        (byte[]? bytes, _, string? problem) = RepositoryConnection.FetchIndex(address, limit + 1, LauncherReleaseRules.RedirectProblem, cancellation, LauncherUpdateSourceConnection.ApiMediaType,
            LauncherReleaseRules.LocationProblem);
        if (cancellation.IsCancellationRequested)
        {
            return (null, ActionResult.Failure(ErrorCode.Cancelled, StoppedMessage));
        }
        return bytes is null ? (null, ActionResult.Failure(ErrorCode.UpdateUnreachable, string.Format(UnreachableMessage, problem)))
            : bytes.Length > limit ? (null, ActionResult.Failure(ErrorCode.UpdateUnreachable, string.Format(TooLargeMessage, address.AbsoluteUri, limit)))
            : (bytes, null);
    }

    // update-download: {"update", "confirmed", "integrity"} and, after a download, {"staged"} (the staged release folder), or {"upToDate": true}.
    // confirm false contacts nothing. Refusals: UPDATE_NOT_MANAGED, GAME_RUNNING, UPDATE_FOLDER_NOT_WRITABLE, OPERATION_IN_PROGRESS, the fetch and
    // download refusals, UPDATE_HASH_MISMATCH, UPDATE_INVALID.
    public static ActionResult Download(LauncherUpdateArguments arguments, IProgress<ProgressLine>? progress = null, CancellationToken cancellation = default)
    {
        string install = LauncherUpdateActions.InstallOf(arguments.LauncherFolder);
        ActionResult? refused = LauncherUpdateActions.RefusalOf(install);
        if (refused is not null || !arguments.Confirm)
        {
            return refused ?? Answer(install, false, null);
        }
        (LauncherRelease? release, ActionResult? failure) = FetchRelease(progress, cancellation);
        if (failure is not null || !LauncherReleaseRules.IsNewer(LauncherUpdateActions.VersionOf(install), release))
        {
            return failure ?? ActionResult.Success(new Dictionary<string, object?> { [UpToDateKey] = true, [LauncherUpdateActions.UpdateKey] = LauncherUpdateActions.StatusOf(install) });
        }
        return DownloadRelease(install, release!, progress, cancellation);
    }

    // One known release downloaded and staged (Download, and the automatic install at start): under the update lock; refused while an interrupted
    // swap's journal is there (its kept and release folders are what puts the old files back); a whole staged folder of that version is used again.
    internal static ActionResult DownloadRelease(string install, LauncherRelease release, IProgress<ProgressLine>? progress, CancellationToken cancellation)
    {
        using IDisposable? held = LauncherUpdateStoreConnection.LockOperation();
        if (held is null || LauncherUpdateStoreConnection.JournalExists())
        {
            return ActionResult.Failure(held is null ? ErrorCode.OperationInProgress : ErrorCode.UpdateApplyFailed, held is null ? BusyMessage : InterruptedMessage);
        }
        if (LauncherUpdateActions.ReadyFolder(release.Version) is { } ready)
        {
            return Answer(install, true, ready);
        }
        LauncherUpdateStoreConnection.Sweep(LauncherUpdateActions.KeptFolders());
        string? work = LauncherUpdateStoreConnection.CreateDownload();
        (string? staged, ActionResult? stopped) = work is null ? (null, ActionResult.Failure(ErrorCode.Internal, WorkMessage)) : Fetched(work, release!, progress, cancellation);
        if (work is not null)
        {
            LauncherUpdateStoreConnection.Remove(work);
        }
        return stopped ?? Answer(install, true, staged);
    }

    // GAME_RUNNING while any epic.exe runs (from any folder: the launcher's files are never swapped under a game it may have started), or null.
    internal static ActionResult? GameRefusal(Func<bool>? gameRunning = null)
    {
        bool running = (gameRunning ?? (() => GameProcessConnection.IsAnyRunning()))();
        return running ? ActionResult.Failure(ErrorCode.GameRunning, GameMessage) : null;
    }

    private static ActionResult Answer(string install, bool confirmed, string? staged)
    {
        var data = new Dictionary<string, object?>
        {
            [LauncherUpdateActions.UpdateKey] = LauncherUpdateActions.StatusOf(install), [ConfirmedKey] = confirmed, [IntegrityKey] = LauncherReleaseRules.Integrity,
        };
        if (staged is not null)
        {
            data[StagedKey] = staged;
        }
        return ActionResult.Success(data);
    }

    // SHA256SUMS.txt, then the ZIP checked against it, then the staged folder; or the refusal.
    private static (string? Staged, ActionResult? Failure) Fetched(string work, LauncherRelease release, IProgress<ProgressLine>? progress, CancellationToken cancellation)
    {
        (byte[]? sums, ActionResult? sumsFailure) = Fetch(LauncherUpdateSourceConnection.AssetAddress(release.Tag, LauncherReleaseRules.SumsName), LauncherReleaseRules.SumsLimitBytes, cancellation);
        (string? expected, string? unreadable) = sums is null ? (null, null) : LauncherReleaseRules.Sha256Of(sums, release.ZipName);
        if (expected is null)
        {
            return (null, sumsFailure ?? ActionResult.Failure(ErrorCode.UpdateInvalid, $"{unreadable} {Ending}"));
        }
        string zip = LauncherUpdateStoreConnection.FileIn(work, release.ZipName);
        Uri address = LauncherUpdateSourceConnection.AssetAddress(release.Tag, release.ZipName);
        TransferOutcome outcome = RepositoryConnection.Download(address, LauncherReleaseRules.ZipLimitBytes + 1, zip, LauncherReleaseRules.RedirectProblem, Reporter(release.ZipSize, progress), cancellation,
            LauncherReleaseRules.LocationProblem);
        ActionResult? failure = outcome.Cancelled ? ActionResult.Failure(ErrorCode.Cancelled, StoppedMessage)
            : outcome.DiskFull ? ActionResult.Failure(ErrorCode.DiskFull, DiskFullMessage)
            : !outcome.Ok ? ActionResult.Failure(ErrorCode.UpdateUnreachable, string.Format(UnreachableMessage, outcome.Problem))
            : outcome.Size > LauncherReleaseRules.ZipLimitBytes ? ActionResult.Failure(ErrorCode.UpdateUnreachable, string.Format(TooLargeMessage, address.AbsoluteUri, LauncherReleaseRules.ZipLimitBytes))
            : !string.Equals(outcome.Sha256, expected, StringComparison.OrdinalIgnoreCase) ? ActionResult.Failure(ErrorCode.UpdateHashMismatch, string.Format(MismatchMessage, release.ZipName, outcome.Sha256, expected))
            : null;
        return failure is not null ? (null, failure) : Stage(zip, release, progress, cancellation);
    }

    // The "downloading" lines in KiB of the listed size: the first at 0, then one per MiB received.
    private static Action<long>? Reporter(long size, IProgress<ProgressLine>? progress)
    {
        if (progress is null)
        {
            return null;
        }
        int total = (int)Math.Min(int.MaxValue, (size + 1023) / 1024);
        long reported = 0;
        progress.Report(new ProgressLine(DownloadingStep, 0, total));
        return received =>
        {
            if (received / ProgressBytes != reported / ProgressBytes)
            {
                reported = received;
                progress.Report(new ProgressLine(DownloadingStep, (int)Math.Min(total, received / 1024), total));
            }
        };
    }

    // The ZIP checked as a whole, its manifest read, the listed files extracted into a .partial staging folder, checked, and the folder renamed whole.
    private static (string? Staged, ActionResult? Failure) Stage(string zip, LauncherRelease release, IProgress<ProgressLine>? progress, CancellationToken cancellation)
    {
        (IReadOnlyList<ArchiveEntry>? entries, string? unreadable) = ZipArchiveConnection.ListEntries(zip);
        string? refused = entries is null ? string.Format(ArchiveMessage, unreadable) : ZipArchiveRules.ArchiveProblem(release.ZipName, entries, Ending);
        (byte[]? bytes, string? missing) = refused is null ? ZipArchiveConnection.ReadEntryBytes(zip, LauncherManifest.FileName, ManifestLimitBytes, ZipArchiveConnection.NoEntryProblem(LauncherManifest.FileName), "too large") : (null, null);
        (LauncherManifest? manifest, string? problem) = bytes is null ? (null, refused ?? string.Format(ManifestMessage, missing)) : LauncherSwapRules.ManifestOf(bytes);
        IReadOnlyList<ArchiveEntry> chosen = manifest is null ? [] : entries!.Where(entry => entry.Name == LauncherManifest.FileName || manifest.Files.Any(file => file.Path == entry.Name)).ToList();
        problem ??= ZipArchiveRules.ExtractionProblem(release.ZipName, chosen, Ending) ?? SizeProblem(chosen, manifest!);
        string? partial = problem is null ? LauncherUpdateStoreConnection.CreatePartialStaging(release.Version) : null;
        if (partial is null)
        {
            return (null, ActionResult.Failure(problem is null ? ErrorCode.Internal : ErrorCode.UpdateInvalid, problem ?? WorkMessage));
        }
        ActionResult? failure = Extract(zip, partial, chosen, progress, cancellation) ?? Checked(partial, manifest!, release.Version);
        string? staged = failure is null ? LauncherUpdateStoreConnection.FinishStaging(partial) : null;
        if (staged is null)
        {
            LauncherUpdateStoreConnection.Remove(partial);
        }
        return staged is null ? (null, failure ?? ActionResult.Failure(ErrorCode.Internal, WorkMessage)) : (staged, null);
    }

    // Fix stage, 2026-12-13: every entry to extract declares the size its manifest lists (the manifest itself at most 4 MiB), checked before anything is
    // unpacked, so an entry can never unpack to more than the release says; the sentence, or null.
    private static string? SizeProblem(IReadOnlyList<ArchiveEntry> chosen, LauncherManifest manifest)
    {
        foreach (ArchiveEntry entry in chosen)
        {
            long listed = entry.Name == LauncherManifest.FileName ? Math.Min(entry.Length, ManifestLimitBytes) : manifest.Files.First(file => file.Path == entry.Name).Size;
            if (entry.Length != listed)
            {
                return string.Format(System.Globalization.CultureInfo.InvariantCulture, SizeMessage, entry.Name, entry.Length, listed);
            }
        }
        return null;
    }

    private static ActionResult? Extract(string zip, string folder, IReadOnlyList<ArchiveEntry> chosen, IProgress<ProgressLine>? progress, CancellationToken cancellation)
    {
        for (int index = 0; index < chosen.Count; index++)
        {
            progress?.Report(new ProgressLine(ExtractingStep, index, chosen.Count));
            string? target = LauncherInstallConnection.PrepareTarget(folder, chosen[index].Name);
            TransferOutcome outcome = target is null ? new TransferOutcome(false, 0, null, Problem: WorkMessage) : ZipArchiveConnection.ExtractEntry(zip, chosen[index].Name, target, null, cancellation);
            if (!outcome.Ok)
            {
                return outcome.Cancelled ? ActionResult.Failure(ErrorCode.Cancelled, StoppedMessage) : outcome.DiskFull ? ActionResult.Failure(ErrorCode.DiskFull, DiskFullMessage)
                    : ActionResult.Failure(ErrorCode.UpdateInvalid, string.Format(ArchiveMessage, outcome.Problem));
            }
        }
        return null;
    }

    // The staged folder holds every listed file with its listed bytes, and the manifest is for this release's version.
    private static ActionResult? Checked(string folder, LauncherManifest manifest, string version)
    {
        IReadOnlyDictionary<string, LauncherFile?> readings = LauncherInstallConnection.Readings(folder, manifest.Files.Select(file => file.Path));
        string? problem = LauncherSwapRules.ManifestProblem(manifest, version, readings);
        return problem is null ? null : ActionResult.Failure(ErrorCode.UpdateInvalid, $"{problem} {Ending}");
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Cli/Program.cs (update-download), launcher/Core/Actions/LauncherUpdateActions.cs and, from Settings, by the app)
}
