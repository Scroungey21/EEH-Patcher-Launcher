// FILE: launcher/App/Screens/ModsBrowseWording.cs
// WHAT: Every sentence of the Mods screen's Browse view (BUILD_PROMPT 5.4, plan D.8): a repository row's title and status, the add field, the offline note, an available mod's line and button, the download sheet (source and size before anything is contacted, the SHA-256 checked after), its steps and its result, and the size of a download in words.
// ROLE: Screens
// TALKS TO: launcher/Core/Shapes/RepositoryListing.cs, launcher/Core/Shapes/RepositoryMod.cs, launcher/Core/Shapes/RepositoryDownload.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Actions/RepositoryActions.cs
// EDIT HERE: the concept's texts (#modsBrowse) and plan D.8's are the constants.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using EEH.Core.Actions;
using EEH.Core.Shapes;

namespace EEH.Launcher.Screens;

public static class ModsBrowseWording
{
    public const string AddedTitle = "Added repository";
    public const string NotRefreshedLine = "Not refreshed";
    public const string FieldName = "Repository index URL";
    public const string FieldHint = "Add a repository index URL";
    public const string AddLabel = "Add";
    public const string AddedToast = "Repository added";
    public const string RemovedToast = "Repository removed";
    public const string RefreshLabel = "Refresh";
    public const string RemoveTitle = "Remove this repository?";
    public const string RemoveBody = "Its cached list goes; mods installed from it stay installed.";
    public const string RemoveConfirm = "Remove";
    public const string OfflineNote = "Repositories are only contacted when you open this tab or press Refresh. The game itself never goes online.";
    public const string NoRepositoriesTitle = "No repositories";
    public const string NoRepositoriesLine = "Add a repository's index URL below; nothing is contacted until then.";
    public const string NoModsTitle = "No mods listed";
    public const string NoModsLine = "Refresh a repository to see what it offers.";
    public const string AvailableTitle = "Available";
    public const string InstallLabel = "Install";
    public const string InstalledBadge = "Installed";
    public const string RefreshingLine = "Reading the repositories";
    public const string DownloadingLine = "Downloading";
    public const string CheckingLine = "Checking SHA-256";
    public const string StopWord = "Stop";
    public const string StoppingWord = "Stopping";
    public const string DoneWord = "Done";
    public const string CancelWord = "Cancel";
    public const string InstalledTitle = "Installed, switched off until you enable it";
    public const string MismatchLine = "The download does not match the repository's SHA-256. Nothing was installed.";
    public const string FailedTitle = "Nothing was installed";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static string TitleOf(RepositoryListing listing) => string.IsNullOrWhiteSpace(listing.Name) ? AddedTitle : listing.Name;

    public static string StatusOf(RepositoryListing listing) => listing.Error is { } error
        ? $"Could not be read: {error.Message}"
        : listing.FetchedUtc is DateTimeOffset fetched
            ? string.Create(CultureInfo.InvariantCulture, $"Refreshed {fetched.ToLocalTime():yyyy-MM-dd HH:mm}, {listing.Mods.Count} {(listing.Mods.Count == 1 ? "mod" : "mods")}")
            : NotRefreshedLine;

    public static string RefreshName(RepositoryListing listing) => $"Refresh {TitleOf(listing)}";

    public static string RemoveName(RepositoryListing listing) => $"Remove {TitleOf(listing)}";

    public static string ModLine(RepositoryMod mod, RepositoryListing listing) =>
        $"{mod.Version}, {string.Join(" and ", mod.Platforms.Select(ModsWording.PlatformText))}, {SizeText(mod.Size)}, {TitleOf(listing)}";

    public static string InstallName(RepositoryMod mod) => $"Install {mod.Name} {mod.Version}";

    public static string UpdateLabel(string version) => $"Update to {version}";

    // The download sheet before anything is contacted (plan D.8): what, from where, how big, and the hash checked after.
    public static string DownloadTitle(RepositoryDownload download) => $"Download {download.Name}?";

    public static string DownloadBody(RepositoryDownload download) => $"{SizeText(download.Size)} from {download.Host}";

    public static string HashLine(string sha256) => sha256.Length > 16 ? $"SHA-256 {sha256[..8]}...{sha256[^8..]}, checked after the download" : $"SHA-256 {sha256}, checked after the download";

    public static string DownloadConfirm(RepositoryDownload download) => $"Download {SizeText(download.Size)}";

    public static string StepSentence(ProgressLine line) => line.Step switch
    {
        RepositoryActions.DownloadingStep when line.Total > 0 => string.Create(CultureInfo.InvariantCulture, $"{DownloadingLine} ({line.Done} of {line.Total} KiB)"),
        RepositoryActions.DownloadingStep => DownloadingLine,
        _ => CheckingLine,
    };

    // A size in bytes as a short phrase: bytes, KB or MB with one decimal (1 KB = 1024 bytes, as the download's own KiB progress).
    public static string SizeText(long bytes) => bytes switch
    {
        < 1024 => string.Create(CultureInfo.InvariantCulture, $"{bytes} bytes"),
        < 1024 * 1024 => string.Create(CultureInfo.InvariantCulture, $"{bytes / 1024.0:0.#} KB"),
        _ => string.Create(CultureInfo.InvariantCulture, $"{bytes / 1024.0 / 1024.0:0.#} MB"),
    };

    // ===== 3. RUN: what executes when this file is used =====
    // (none: the Mods screen's Browse and download sections call these)
}
