// FILE: launcher/Core/Actions/RepositoryActions.cs
// WHAT: The mod repository commands (Phase 6, BUILD_PROMPT 5.4 Browse, 6.6, 7.3; CLI repo-list, repo-add, repo-remove, repo-refresh, repo-install): the list from settings and the cached indexes (no network); add and remove (settings only, nothing contacted; remove deletes the cache); refresh (the only index read: each chosen repository fetched, checked and cached); install in two calls, first the preview of source, host, size and SHA-256 from the cache with no network, then, confirmed, the download streamed into mods/downloads/ outside the mods lock, checked against the index (size and SHA-256), and installed through the mod ZIP path. Plus the app's automatic check at start (off by default) and its switch.
// ROLE: Actions
// TALKS TO: launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/LauncherSettings.cs, launcher/Core/Shapes/ModProblem.cs, launcher/Core/Shapes/ModSource.cs, launcher/Core/Shapes/ModSourceKind.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Shapes/RepositoryArguments.cs, launcher/Core/Shapes/RepositoryCache.cs, launcher/Core/Shapes/RepositoryDownload.cs, launcher/Core/Shapes/RepositoryIndex.cs, launcher/Core/Shapes/RepositoryInstallArguments.cs, launcher/Core/Shapes/RepositoryListing.cs, launcher/Core/Shapes/RepositoryMod.cs, launcher/Core/Shapes/RepositorySetting.cs, launcher/Core/Shapes/TransferOutcome.cs, launcher/Core/Rules/RepositoryAddressRules.cs, launcher/Core/Rules/RepositoryRules.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/RepositoryConnection.cs, launcher/Core/Connections/RepositoryStoreConnection.cs, launcher/Core/Actions/ModsActions.cs, launcher/Core/Shapes/Install.cs
// EDIT HERE: the result keys, the progress step and the sentences are the constants in SETUP; what an address, an index and a download may be is launcher/Core/Rules/RepositoryAddressRules.cs and RepositoryRules.cs.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

public static class RepositoryActions
{
    public const string RepositoriesKey = "repositories";
    public const string RepositoryKey = "repository";
    public const string RemovedKey = "removed";
    public const string AutomaticCheckKey = "automaticCheck";
    public const string DownloadKey = "download";
    public const string ConfirmedKey = "confirmed";
    public const string DownloadingStep = "downloading";
    private const long ProgressBytes = 1024 * 1024;
    private const string NoAddressMessage = "Give the repository index address: {\"address\": \"https://...\"}.";
    private const string NoModMessage = "Give the repository address, the mod id and its version: {\"address\", \"id\", \"version\"}.";
    private const string NotAddedMessage = "{0} is not a repository you added. Nothing was changed.";
    private const string NothingAddedMessage = "{0} Nothing was added.";
    private const string SettingsMessage = "The launcher's settings.json could not be written. Nothing was changed.";
    private const string CacheMessage = "The index of {0} was read but could not be kept in the launcher's data folder.";
    private const string AllFailedMessage = "No repository could be refreshed. {0}";
    private const string NoSpaceMessage = "The disk of the launcher's data folder has less free space than the {0} bytes of the download. Nothing was downloaded.";
    private const string FolderMessage = "The launcher's download folder could not be made. Nothing was downloaded.";
    private const string StoppedMessage = "The download was stopped. Nothing was installed.";
    private const string DiskFullMessage = "The disk of the launcher's data folder filled up during the download. Nothing was installed.";
    private const string FailedMessage = "{0}. Nothing was installed.";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // repo-list: {"repositories": [RepositoryListing], "automaticCheck"}, from settings.json and the cached indexes only (no network).
    public static ActionResult List()
    {
        LauncherSettings settings = DataFolderConnection.ReadSettings();
        IReadOnlyList<RepositoryListing> listings = (settings.Repositories ?? []).Select(setting => RepositoryRules.ListingOf(setting, CacheOf(setting.Address))).ToList();
        return ActionResult.Success(new Dictionary<string, object?> { [RepositoriesKey] = listings, [AutomaticCheckKey] = settings.RepositoryCheck ?? false });
    }

    private static RepositoryCache? CacheOf(string address) => RepositoryStoreConnection.ReadCache(RepositoryRules.CacheNameOf(address));

    // repo-add: {"repository": RepositoryListing}; stores the checked address in settings.json and contacts nothing. INVALID_ARGUMENT (no address, already
    // listed, 32 listed), REPOSITORY_INVALID (not https, or http that is not this computer, a user name, a fragment).
    public static ActionResult Add(RepositoryArguments arguments)
    {
        if (string.IsNullOrWhiteSpace(arguments.Address))
        {
            return ActionResult.Failure(ErrorCode.InvalidArgument, NoAddressMessage);
        }
        (Uri? address, string? problem) = RepositoryAddressRules.Parse(arguments.Address);
        if (address is null)
        {
            return ActionResult.Failure(ErrorCode.RepositoryInvalid, string.Format(NothingAddedMessage, problem));
        }
        LauncherSettings settings = DataFolderConnection.ReadSettings();
        (IReadOnlyList<RepositorySetting>? list, string? listProblem) = RepositoryRules.WithRepository(settings.Repositories, address, null);
        if (list is null)
        {
            return ActionResult.Failure(ErrorCode.InvalidArgument, string.Format(NothingAddedMessage, listProblem));
        }
        if (!DataFolderConnection.WriteSettings(settings with { Repositories = list }))
        {
            return ActionResult.Failure(ErrorCode.Internal, SettingsMessage);
        }
        DataFolderConnection.AppendLogLine($"RepositoryActions.Add: added {address.AbsoluteUri} (nothing contacted)");
        return ActionResult.Success(new Dictionary<string, object?> { [RepositoryKey] = RepositoryRules.ListingOf(list[^1], CacheOf(address.AbsoluteUri)) });
    }

    // repo-remove: {"removed": address}; the settings entry and its cached index deleted. INVALID_ARGUMENT (no address), REPOSITORY_NOT_FOUND.
    public static ActionResult Remove(RepositoryArguments arguments)
    {
        if (string.IsNullOrWhiteSpace(arguments.Address))
        {
            return ActionResult.Failure(ErrorCode.InvalidArgument, NoAddressMessage);
        }
        LauncherSettings settings = DataFolderConnection.ReadSettings();
        RepositorySetting? setting = RepositoryRules.SettingOf(settings.Repositories, arguments.Address);
        (IReadOnlyList<RepositorySetting>? list, _) = RepositoryRules.WithoutRepository(settings.Repositories, arguments.Address);
        if (setting is null || list is null)
        {
            return ActionResult.Failure(ErrorCode.RepositoryNotFound, string.Format(NotAddedMessage, arguments.Address.Trim()));
        }
        if (!DataFolderConnection.WriteSettings(settings with { Repositories = list.Count == 0 ? null : list }))
        {
            return ActionResult.Failure(ErrorCode.Internal, SettingsMessage);
        }
        RepositoryStoreConnection.DeleteCache(RepositoryRules.CacheNameOf(setting.Address));
        DataFolderConnection.AppendLogLine($"RepositoryActions.Remove: removed {setting.Address}");
        return ActionResult.Success(new Dictionary<string, object?> { [RemovedKey] = setting.Address });
    }

    // repo-refresh: {"repositories": [RepositoryListing with error]}: the one repository named, else every one added (none added: nothing contacted).
    // ok:false only when every repository failed (the first failure's code: REPOSITORY_UNREACHABLE or REPOSITORY_INVALID). REPOSITORY_NOT_FOUND when
    // the address named was never added.
    public static ActionResult Refresh(RepositoryArguments arguments, CancellationToken cancellation = default)
    {
        LauncherSettings settings = DataFolderConnection.ReadSettings();
        IReadOnlyList<RepositorySetting> all = settings.Repositories ?? [];
        RepositorySetting? named = arguments.Address is null ? null : RepositoryRules.SettingOf(all, arguments.Address);
        if (arguments.Address is not null && named is null)
        {
            return ActionResult.Failure(ErrorCode.RepositoryNotFound, string.Format(NotAddedMessage, arguments.Address.Trim()));
        }
        IReadOnlyList<RepositoryListing> listings = (named is null ? all : [named]).Select(setting => RefreshOne(setting, cancellation)).ToList();
        KeepNames(listings);
        if (listings.Count > 0 && listings.All(listing => listing.Error is not null))
        {
            ModProblem first = listings[0].Error!;
            return ActionResult.Failure(first.Code, string.Format(AllFailedMessage, string.Join(" ", listings.Select(listing => listing.Error!.Message))));
        }
        return ActionResult.Success(new Dictionary<string, object?> { [RepositoriesKey] = listings });
    }

    // One repository read: the address checked again (a hand-edited settings file is refused before any connection), fetched, parsed and cached. The
    // listing shows the cached index it had when this fails.
    private static RepositoryListing RefreshOne(RepositorySetting setting, CancellationToken cancellation)
    {
        (Uri? address, string? problem) = RepositoryAddressRules.Parse(setting.Address);
        if (address is null)
        {
            return RepositoryRules.ListingOf(setting, CacheOf(setting.Address), new ModProblem(ErrorCode.RepositoryInvalid, problem!));
        }
        (byte[]? bytes, Uri? final, string? unreachable) = RepositoryConnection.FetchIndex(address, RepositoryRules.MaximumIndexBytes + 1, RepositoryAddressRules.RedirectProblem, cancellation);
        (RepositoryIndex? Index, ModProblem? Problem) parsed = bytes is null ? (null, new ModProblem(ErrorCode.RepositoryUnreachable, unreachable!)) : RepositoryRules.ParseIndex(bytes, final!);
        (RepositoryIndex? index, ModProblem? invalid) = parsed;
        if (index is null)
        {
            DataFolderConnection.AppendLogLine($"RepositoryActions.Refresh: {setting.Address}: {invalid!.Message}");
            return RepositoryRules.ListingOf(setting, CacheOf(setting.Address), invalid);
        }
        var cache = new RepositoryCache(setting.Address, DateTimeOffset.UtcNow, index);
        bool kept = RepositoryStoreConnection.WriteCache(RepositoryRules.CacheNameOf(setting.Address), cache);
        DataFolderConnection.AppendLogLine($"RepositoryActions.Refresh: {setting.Address}: {index.Mods.Count} mods, {index.Problems.Count} left out");
        return RepositoryRules.ListingOf(setting, cache, kept ? null : new ModProblem(ErrorCode.Internal, string.Format(CacheMessage, setting.Address)));
    }

    // The names the indexes gave, kept in settings.json for the rows of repositories that were read (settings written only when a name changed).
    private static void KeepNames(IReadOnlyList<RepositoryListing> listings)
    {
        LauncherSettings settings = DataFolderConnection.ReadSettings();
        IReadOnlyList<RepositorySetting> list = settings.Repositories ?? [];
        IReadOnlyList<RepositorySetting> named = listings.Where(listing => listing.Error is null)
            .Aggregate(list, (current, listing) => RepositoryRules.WithName(current, listing.Address, listing.Name));
        if (!named.SequenceEqual(list) && !DataFolderConnection.WriteSettings(settings with { Repositories = named }))
        {
            DataFolderConnection.AppendLogLine("RepositoryActions.KeepNames: the index names could not be kept in settings.json");
        }
    }

    // repo-install. confirm false: {"download": RepositoryDownload, "confirmed": false} from the cache only, nothing contacted. confirm true: the download
    // (progress "downloading" in KiB), then mod-install's {"mod", "changed"} plus "download" and "confirmed". Refusals: INVALID_ARGUMENT,
    // REPOSITORY_NOT_FOUND (not added, not in the cached index, or its SHA-256 changed since the preview), REPOSITORY_INVALID, REPOSITORY_UNREACHABLE,
    // REPOSITORY_DOWNLOAD_MISMATCH, DISK_FULL, CANCELLED, and mod-install's own (MOD_INVALID when the ZIP lacks a sha256 or holds another id or version).
    public static ActionResult Install(RepositoryInstallArguments arguments, IProgress<ProgressLine>? progress, CancellationToken cancellation = default)
    {
        (RepositoryDownload? download, ActionResult? refused) = DownloadFor(arguments);
        if (download is null)
        {
            return refused!;
        }
        if (!arguments.Confirm)
        {
            return ActionResult.Success(new Dictionary<string, object?> { [DownloadKey] = download, [ConfirmedKey] = false });
        }
        DataFolderConnection.AppendLogLine($"RepositoryActions.Install: {download.Id} {download.Version} from {download.Address} ({download.Size} bytes) confirmed");
        (string? zip, ActionResult? failure) = Fetch(download, progress, cancellation);
        if (zip is null)
        {
            return failure!;
        }
        try
        {
            var source = new ModSource(ModSourceKind.Repository, RepositoryRules.DownloadFileName(download), download.Sha256, download.Repository);
            ActionResult installed = ModsActions.InstallDownloaded(zip, source, download.Id, download.Version, arguments.Replace, progress, cancellation);
            return installed.Ok ? ActionResult.Success(new Dictionary<string, object?>(installed.Data!) { [DownloadKey] = download, [ConfirmedKey] = true }) : installed;
        }
        finally
        {
            RepositoryStoreConnection.DeleteDownload(zip);
        }
    }

    // What the arguments name, from settings.json and the cached index only: the repository added, the mod listed, its address checked again, and the
    // SHA-256 the user confirmed still the cached one.
    private static (RepositoryDownload? Download, ActionResult? Refused) DownloadFor(RepositoryInstallArguments arguments)
    {
        if (string.IsNullOrWhiteSpace(arguments.Address) || string.IsNullOrWhiteSpace(arguments.Id) || string.IsNullOrWhiteSpace(arguments.Version))
        {
            return (null, ActionResult.Failure(ErrorCode.InvalidArgument, NoModMessage));
        }
        RepositorySetting? setting = RepositoryRules.SettingOf(DataFolderConnection.ReadSettings().Repositories, arguments.Address);
        (Uri? index, string? problem) = RepositoryAddressRules.Parse(setting?.Address);
        if (setting is null || index is null)
        {
            return (null, setting is null ? ActionResult.Failure(ErrorCode.RepositoryNotFound, string.Format(NotAddedMessage, arguments.Address.Trim()))
                : ActionResult.Failure(ErrorCode.RepositoryInvalid, problem!));
        }
        (RepositoryMod? mod, ModProblem? missing) = RepositoryRules.FindMod(CacheOf(setting.Address), setting.Address, arguments.Id.Trim(), arguments.Version.Trim());
        (RepositoryDownload? Download, ModProblem? Problem) checkedDownload = mod is null ? (null, missing) : RepositoryRules.DownloadOf(index, mod);
        (RepositoryDownload? download, ModProblem? invalid) = checkedDownload;
        ModProblem? refusal = invalid ?? RepositoryRules.ConfirmedProblem(download!, arguments.Sha256);
        return refusal is null ? (download, null) : (null, ActionResult.Failure(refusal.Code, refusal.Message));
    }

    // The confirmed download streamed into mods/downloads/<stamp>.zip.writing outside the mods lock (critique M7), at most one byte past the listed
    // size, checked against the index and renamed to <stamp>.zip; or the refusal, with the file deleted.
    private static (string? Zip, ActionResult? Failure) Fetch(RepositoryDownload download, IProgress<ProgressLine>? progress, CancellationToken cancellation)
    {
        RepositoryStoreConnection.SweepDownloads(DateTimeOffset.UtcNow);
        if (FileSystemConnection.FreeBytesAt(DataFolderConnection.Root) is { } free && free < download.Size)
        {
            return (null, ActionResult.Failure(ErrorCode.DiskFull, string.Format(NoSpaceMessage, download.Size)));
        }
        string? writing = RepositoryStoreConnection.BeginDownload();
        if (writing is null)
        {
            return (null, ActionResult.Failure(ErrorCode.Internal, FolderMessage));
        }
        TransferOutcome outcome = RepositoryConnection.Download(new Uri(download.Address), download.Size + 1, writing, RepositoryAddressRules.RedirectProblem, Reporter(download.Size, progress), cancellation);
        ModProblem? mismatch = outcome.Ok ? RepositoryRules.DownloadProblem(download, outcome.Size, outcome.Sha256) : null;
        ActionResult? failure = outcome.Cancelled ? ActionResult.Failure(ErrorCode.Cancelled, StoppedMessage)
            : outcome.DiskFull ? ActionResult.Failure(ErrorCode.DiskFull, DiskFullMessage)
            : !outcome.Ok ? ActionResult.Failure(ErrorCode.RepositoryUnreachable, string.Format(FailedMessage, outcome.Problem?.TrimEnd('.')))
            : mismatch is not null ? ActionResult.Failure(mismatch.Code, mismatch.Message)
            : null;
        string? zip = failure is null ? RepositoryStoreConnection.FinishDownload(writing) : null;
        if (failure is not null)
        {
            RepositoryStoreConnection.DeleteDownload(writing);
        }
        return zip is null ? (null, failure ?? ActionResult.Failure(ErrorCode.Internal, FolderMessage)) : (zip, null);
    }

    // The "downloading" lines in KiB: the first at 0, then one per MiB received and the last at the end (never one per block).
    private static Action<long>? Reporter(long size, IProgress<ProgressLine>? progress)
    {
        if (progress is null)
        {
            return null;
        }
        int total = KibOf(size);
        long reported = 0;
        progress.Report(new ProgressLine(DownloadingStep, 0, total));
        return received =>
        {
            if (received / ProgressBytes != reported / ProgressBytes || received >= size)
            {
                reported = received;
                progress.Report(new ProgressLine(DownloadingStep, Math.Min(KibOf(received), total), total));
            }
        };
    }

    private static int KibOf(long bytes) => (int)Math.Min(int.MaxValue, (bytes + 1023) / 1024);

    // The automatic check at launcher start (BUILD_PROMPT 5.9 "automatic repository check (off)"): null, with nothing contacted, while the setting is off
    // or no repository was added; otherwise one refresh of every repository (never a download).
    public static ActionResult? CheckAtStart(CancellationToken cancellation = default)
    {
        LauncherSettings settings = DataFolderConnection.ReadSettings();
        return settings.RepositoryCheck == true && settings.Repositories is { Count: > 0 } ? Refresh(new RepositoryArguments(), cancellation) : null;
    }

    // The Settings switch of the automatic check: {"automaticCheck"}; off is stored as nothing (the default).
    public static ActionResult SetAutomaticCheck(bool on)
    {
        bool written = DataFolderConnection.WriteSettings(DataFolderConnection.ReadSettings() with { RepositoryCheck = on ? true : null });
        DataFolderConnection.AppendLogLine($"RepositoryActions.SetAutomaticCheck: {(on ? "on" : "off")}{(written ? "" : " (not written)")}");
        return written ? ActionResult.Success(new Dictionary<string, object?> { [AutomaticCheckKey] = on }) : ActionResult.Failure(ErrorCode.Internal, SettingsMessage);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Cli/Program.cs and, from Mods > Browse and Settings, by the app)
}
