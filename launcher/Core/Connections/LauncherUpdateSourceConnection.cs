// FILE: launcher/Core/Connections/LauncherUpdateSourceConnection.cs
// WHAT: Where the launcher's own updates come from (2026-12-13), as named settings in one place: GitHub's API list of this project's releases (github.com/Scroungey21/EEH-Patcher-Launcher), its release page, and the folder its release assets are downloaded from (an asset's address is built from that base, the release's tag and the asset's name, never copied from GitHub's answer). All https. A test override (the variable EEH_UPDATE_SOURCE, read at every use) replaces the three with paths on one base address that must be on this computer (127.0.0.1, [::1], localhost), so a test never reaches the internet and the override can never send a download elsewhere. The network itself is launcher/Core/Connections/RepositoryConnection.cs.
// ROLE: Connections
// TALKS TO: launcher/Core/Connections/DataFolderConnection.cs
// EDIT HERE: the repository, the addresses and the override's paths are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
namespace EEH.Core.Connections;

public static class LauncherUpdateSourceConnection
{
    public const string OverrideVariable = "EEH_UPDATE_SOURCE";
    public const string Repository = "Scroungey21/EEH-Patcher-Launcher";
    // GitHub's REST answer GET /repos/{owner}/{repo}/releases: a list of releases, newest first, each with tag_name, draft, prerelease, html_url and
    // assets [{name, size, browser_download_url}] (GitHub's documentation, read 2026-12-13; an empty list when there is no release yet).
    public const string ReleasesList = "https://api.github.com/repos/" + Repository + "/releases?per_page=30";
    public const string ReleasePage = "https://github.com/" + Repository + "/releases";
    // An asset of a published release: <this>/<tag>/<asset name> (GitHub answers it with a redirect to its asset host).
    public const string DownloadFolder = "https://github.com/" + Repository + "/releases/download/";
    // GitHub's media type for its REST API.
    public const string ApiMediaType = "application/vnd.github+json";
    private const string OverrideList = "releases.json";
    private const string OverridePage = "releases";
    private const string OverrideDownloads = "download/";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The test override: a base address on this computer, or null for GitHub. A value that is not on this computer is ignored (logged).
    public static Uri? Override => Accepted(Environment.GetEnvironmentVariable(OverrideVariable));

    private static Uri? Accepted(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }
        bool parsed = Uri.TryCreate(text.Trim(), UriKind.Absolute, out Uri? address);
        bool local = parsed && address!.IsLoopback && (address.Scheme == Uri.UriSchemeHttp || address.Scheme == Uri.UriSchemeHttps);
        if (!local)
        {
            DataFolderConnection.AppendLogLine($"LauncherUpdateSourceConnection: the override {text} is not an address on this computer; GitHub stays");
            return null;
        }
        return address!.AbsoluteUri.EndsWith('/') ? address : new Uri(address!.AbsoluteUri + "/");
    }

    public static Uri ListAddress => Under(OverrideList) ?? new Uri(ReleasesList);

    public static Uri PageAddress => Under(OverridePage) ?? new Uri(ReleasePage);

    // An asset's address: the download folder, the tag and the name, each escaped (the tag and name come from a release the rules accepted).
    public static Uri AssetAddress(string tag, string name) => new(Under(OverrideDownloads) ?? new Uri(DownloadFolder), Uri.EscapeDataString(tag) + "/" + Uri.EscapeDataString(name));

    private static Uri? Under(string path) => Override is { } local ? new Uri(local, path) : null;

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/LauncherUpdateActions.cs and launcher/Core/Actions/LauncherDownloadActions.cs; tests set the variable)
}
