// FILE: launcher/Core/Rules/LauncherReleaseRules.cs
// WHAT: Pure decisions about the launcher's own releases on GitHub (2026-12-13): the asset names (EEH-Launcher-v<version>-win-x64.zip and SHA256SUMS.txt), the newest usable release in GitHub's answer to GET /repos/{owner}/{repo}/releases (drafts, prereleases, unreadable tags and releases missing either asset skipped), the ZIP's SHA-256 read from SHA256SUMS.txt (strict lines, the name once), whether a release is later than this launcher, when the daily check is due, which redirect may be followed (the repository rule, plus GitHub's own hosts only for an internet source), the size limits and the notice about what the sums prove.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/LauncherRelease.cs, launcher/Core/Shapes/LauncherVersion.cs, launcher/Core/Rules/LauncherVersionRules.cs, launcher/Core/Rules/RepositoryAddressRules.cs
// EDIT HERE: the names, limits, hosts and sentences are the constants in SETUP; the addresses are launcher/Core/Connections/LauncherUpdateSourceConnection.cs.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class LauncherReleaseRules
{
    public const string SumsName = "SHA256SUMS.txt";
    public const int ListLimitBytes = 2 * 1024 * 1024;
    public const int SumsLimitBytes = 64 * 1024;
    public const long ZipLimitBytes = 512L * 1024 * 1024;
    public const string Integrity = "The list of file fingerprints (SHA256SUMS.txt) comes from the same GitHub release as the download, so it proves the download arrived whole, not who made it; the launcher trusts the release because it comes from this project's own GitHub repository.";
    // Where GitHub answers the API and serves release assets (github.com redirects an asset to objects.githubusercontent.com, and since 2025 to
    // release-assets.githubusercontent.com); an internet source may lead nowhere else.
    private static readonly IReadOnlyList<string> GitHubHosts = ["github.com", "api.github.com", "objects.githubusercontent.com", "release-assets.githubusercontent.com"];
    private static readonly TimeSpan CheckEvery = TimeSpan.FromDays(1);
    private static readonly JsonDocumentOptions DocumentOptions = new() { MaxDepth = 16 };
    private static readonly Regex SumsLine = new(@"^([0-9A-Fa-f]{64}) [ *](.+)$", RegexOptions.CultureInvariant);
    private const string NotListMessage = "GitHub's answer about the launcher's releases is not a list of releases.";
    private const string SumsLineMessage = "SHA256SUMS.txt holds a line the launcher cannot read: \"{0}\".";
    private const string SumsMissingMessage = "SHA256SUMS.txt names no {0}.";
    private const string SumsTwiceMessage = "SHA256SUMS.txt names {0} more than once.";
    private const string HostMessage = "{0} is not one of GitHub's addresses, so the launcher does not follow it.";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The release ZIP's name for a version ("EEH-Launcher-v0.0.3a-win-x64.zip").
    public static string ZipNameOf(string version) => $"EEH-Launcher-v{version}-win-x64.zip";

    // The newest usable release in a list (or one release object), or (null, null) when there is none; (null, sentence) only when the answer is not
    // JSON of that shape. now stamps the result.
    public static (LauncherRelease? Release, string? Problem) NewestOf(byte[] json, DateTimeOffset now)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(json, DocumentOptions);
            JsonElement root = document.RootElement;
            IEnumerable<JsonElement> releases = root.ValueKind == JsonValueKind.Array ? root.EnumerateArray() : root.ValueKind == JsonValueKind.Object ? [root] : [];
            if (root.ValueKind is not (JsonValueKind.Array or JsonValueKind.Object))
            {
                return (null, NotListMessage);
            }
            LauncherRelease? newest = null;
            foreach (LauncherRelease release in releases.Select(element => ReleaseOf(element, now)).OfType<LauncherRelease>())
            {
                newest = newest is null || LauncherVersionRules.IsLater(release.Version, newest.Version) ? release : newest;
            }
            return (newest, null);
        }
        catch (JsonException)
        {
            return (null, NotListMessage);
        }
    }

    // One release as the launcher can use it, or null: not a draft, not a prerelease, a readable tag, and both assets with a size.
    private static LauncherRelease? ReleaseOf(JsonElement element, DateTimeOffset now)
    {
        if (element.ValueKind != JsonValueKind.Object || IsTrue(element, "draft") || IsTrue(element, "prerelease"))
        {
            return null;
        }
        (LauncherVersion? version, _) = LauncherVersionRules.Parse(TextOf(element, "tag_name"));
        if (version is null)
        {
            return null;
        }
        string text = LauncherVersionRules.TextOf(version);
        long? zip = AssetSize(element, ZipNameOf(text));
        long? sums = AssetSize(element, SumsName);
        string page = TextOf(element, "html_url") ?? string.Empty;
        return zip is null || sums is null ? null : new LauncherRelease(text, TextOf(element, "tag_name")!, page, ZipNameOf(text), zip.Value, sums.Value, now);
    }

    // The size of the asset with exactly this name (an uploaded asset of 1 byte or more), or null.
    private static long? AssetSize(JsonElement release, string name)
    {
        if (!release.TryGetProperty("assets", out JsonElement assets) || assets.ValueKind != JsonValueKind.Array)
        {
            return null;
        }
        JsonElement? asset = assets.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.Object && TextOf(item, "name") == name)
            .Select(item => (JsonElement?)item).FirstOrDefault();
        bool sized = asset is { } found && found.TryGetProperty("size", out JsonElement size) && size.ValueKind == JsonValueKind.Number && size.TryGetInt64(out long bytes) && bytes > 0;
        return sized ? asset!.Value.GetProperty("size").GetInt64() : null;
    }

    private static bool IsTrue(JsonElement element, string name) => element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.True;

    private static string? TextOf(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    // The upper-case SHA-256 SHA256SUMS.txt gives for name ("<64 hex>  <name>" or "<64 hex> *<name>", one per line, blank lines allowed), or the sentence:
    // a line of any other shape, the name missing, or the name twice.
    public static (string? Sha256, string? Problem) Sha256Of(byte[] sums, string name)
    {
        string? found = null;
        foreach (string line in Encoding.UTF8.GetString(sums).Replace("\r", string.Empty).Split('\n').Where(line => line.Trim().Length > 0))
        {
            Match match = SumsLine.Match(line.TrimEnd());
            if (!match.Success)
            {
                return (null, Format(SumsLineMessage, line.Length > 80 ? line[..80] : line));
            }
            if (match.Groups[2].Value == name)
            {
                if (found is not null)
                {
                    return (null, Format(SumsTwiceMessage, name));
                }
                found = match.Groups[1].Value.ToUpperInvariant();
            }
        }
        return found is null ? (null, Format(SumsMissingMessage, name)) : (found, null);
    }

    // True when the release is later than the running launcher's version.
    public static bool IsNewer(string currentVersion, LauncherRelease? latest) => latest is not null && LauncherVersionRules.IsLater(latest.Version, currentVersion);

    // The daily check is due when nothing was checked yet, a day has passed, or the last check claims a time more than a day ahead (a clock moved back).
    public static bool CheckDue(LauncherRelease? latest, DateTimeOffset? lastChecked, DateTimeOffset now)
    {
        DateTimeOffset? last = lastChecked ?? latest?.CheckedUtc;
        return last is null || now - last.Value >= CheckEvery || last.Value - now > CheckEvery;
    }

    // One redirect hop or resolved address: the repository rule (https only, http only on this computer, no https to http, an internet source never
    // reaches this computer or a private network, a local one never leaves it), then an internet name must be one of GitHub's hosts. An address
    // written as numbers is judged by the repository rule alone (that is how the connection checks the address a name resolved to).
    public static string? RedirectProblem(Uri origin, Uri target)
    {
        string? problem = RepositoryAddressRules.RedirectProblem(origin, target);
        if (problem is not null || RepositoryAddressRules.IsLoopback(target) || target.HostNameType is UriHostNameType.IPv4 or UriHostNameType.IPv6)
        {
            return problem;
        }
        return GitHubHosts.Contains(RepositoryAddressRules.HostOf(target)) ? null : Format(HostMessage, target.Host);
    }

    // A redirect's Location on top of RedirectProblem (fix stage, 2026-12-13): an internet address written as numbers is refused, so only a GitHub
    // host name is ever followed (RedirectProblem lets numbers through because the connection judges each resolved address with it).
    public static string? LocationProblem(Uri origin, Uri target) =>
        !RepositoryAddressRules.IsLoopback(target) && target.HostNameType is UriHostNameType.IPv4 or UriHostNameType.IPv6 ? Format(HostMessage, target.Host) : null;

    private static string Format(string pattern, params object[] values) => string.Format(CultureInfo.InvariantCulture, pattern, values);

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by the launcher update actions and launcher/Tests/Rules/LauncherReleaseRulesTests.cs)
}
