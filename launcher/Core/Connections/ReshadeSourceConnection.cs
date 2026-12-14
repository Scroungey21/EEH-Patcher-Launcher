// FILE: launcher/Core/Connections/ReshadeSourceConnection.cs
// WHAT: Where the optional ReShade add-on is read from (2026-12-13), as named settings in one place: the reshade.me home page (the newest ReShade_Setup_<version>.exe link), the reshade.me downloads folder (the official setup exe), GitHub's branch JSON of crosire/reshade-shaders "slim" (the shaders commit) and that branch's ZIP. All https. A test override (the variable EEH_RESHADE_SOURCE, read at every use) replaces the four with paths on one base address that must be on this computer (127.0.0.1, [::1], localhost), so a test never reaches the internet and the override can never send a download elsewhere. The network itself is launcher/Core/Connections/RepositoryConnection.cs (the one HttpClient, redirects checked by hand, the test guard).
// ROLE: Connections
// TALKS TO: launcher/Core/Connections/DataFolderConnection.cs
// EDIT HERE: the four addresses and the override's paths are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
namespace EEH.Core.Connections;

public static class ReshadeSourceConnection
{
    public const string OverrideVariable = "EEH_RESHADE_SOURCE";
    // The page whose "Download ReShade x.y.z" link names the newest setup (read 2026-12-13: href="/downloads/ReShade_Setup_6.9.0.exe").
    public const string HomePage = "https://reshade.me/";
    public const string DownloadsFolder = "https://reshade.me/downloads/";
    // GitHub's REST answer GET /repos/{owner}/{repo}/branches/{branch}: {"name": "slim", "commit": {"sha": "<40 hex>", ...}, ...}.
    public const string ShadersBranch = "https://api.github.com/repos/crosire/reshade-shaders/branches/slim";
    // The address the official installer's EffectPackages.ini gives for "Standard effects" (GitHub answers it with a redirect to codeload.github.com).
    public const string ShadersArchive = "https://github.com/crosire/reshade-shaders/archive/slim.zip";
    private const string OverridePage = "index.html";
    private const string OverrideDownloads = "downloads/";
    private const string OverrideBranch = "branches/slim.json";
    private const string OverrideArchive = "archive/slim.zip";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The test override: a base address on this computer, or null for the real sources. A value that is not on this computer is ignored (logged).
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
            DataFolderConnection.AppendLogLine($"ReshadeSourceConnection: the override {text} is not an address on this computer; the real sources stay");
            return null;
        }
        return address!.AbsoluteUri.EndsWith('/') ? address : new Uri(address!.AbsoluteUri + "/");
    }

    public static Uri PageAddress => Under(OverridePage) ?? new Uri(HomePage);

    // The setup's address: the downloads folder and a file name built by the caller from a version read off the page (never a link copied from it).
    public static Uri SetupAddress(string fileName) => new(SetupFolder, Uri.EscapeDataString(fileName));

    // The folder the setup is read from (the preview shows it with the file name pattern).
    public static Uri SetupFolder => Under(OverrideDownloads) ?? new Uri(DownloadsFolder);

    public static Uri BranchAddress => Under(OverrideBranch) ?? new Uri(ShadersBranch);

    public static Uri ArchiveAddress => Under(OverrideArchive) ?? new Uri(ShadersArchive);

    private static Uri? Under(string path) => Override is { } local ? new Uri(local, path) : null;

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/ReshadeDownloadActions.cs and launcher/Core/Actions/ReshadeInstallActions.cs; tests set the variable)
}
