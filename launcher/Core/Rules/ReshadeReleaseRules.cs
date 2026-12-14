// FILE: launcher/Core/Rules/ReshadeReleaseRules.cs
// WHAT: Pure decisions about where the optional ReShade add-on comes from and when it is newer (2026-12-13): the newest "ReShade_Setup_<x.y.z>.exe" named on the reshade.me page (never the "_Addon" build), the commit of the crosire/reshade-shaders "slim" branch from GitHub's branch JSON, the setup's file name, whether a launcher install is older than the newest found, when the daily check is due, which redirect may be followed (the repository rule: https only, http only on this computer, never from https to http), the size limits and the two notices.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/ReshadeRecord.cs, launcher/Core/Shapes/ReshadeRelease.cs, launcher/Core/Shapes/SemanticVersion.cs, launcher/Core/Rules/SemanticVersionRules.cs, launcher/Core/Rules/RepositoryAddressRules.cs
// EDIT HERE: the limits, the day and the notices are the constants in SETUP; the base addresses are in launcher/Core/Connections/ReshadeSourceConnection.cs.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class ReshadeReleaseRules
{
    public const int PageLimitBytes = 2 * 1024 * 1024;
    public const int BranchLimitBytes = 1024 * 1024;
    public const long SetupLimitBytes = 64L * 1024 * 1024;
    public const long ShadersLimitBytes = 32L * 1024 * 1024;
    // What the unchecked downloads may unpack to (fix stage, 2026-12-13): ReShade32.dll is a few MiB, the slim shaders about 600 files and 20 MiB.
    public const long DllLimitBytes = 32L * 1024 * 1024;
    public const long ShaderFilesLimitBytes = 128L * 1024 * 1024;
    public const int ShaderFilesLimit = 4000;
    // The branch the official installer downloads for its required "Standard effects" package (EffectPackages.ini on the "list" branch of
    // crosire/reshade-shaders names https://github.com/crosire/reshade-shaders/archive/slim.zip), read 2026-12-13.
    public const string ShadersBranch = "slim";
    public const string Affiliation = "The EEH launcher is not affiliated with ReShade or its author; ReShade comes from reshade.me and its shaders from github.com/crosire/reshade-shaders.";
    public const string Checksums = "ReShade publishes no list of file fingerprints, so the launcher cannot check the download against one; it records the fingerprint (SHA-256) of what it downloaded.";
    private static readonly TimeSpan CheckEvery = TimeSpan.FromDays(1);
    // Where the ReShade downloads may lead: the reshade.me site, and GitHub's API and archive hosts for the shaders (github.com redirects an archive to
    // codeload.github.com). From the hosts' documentation and the addresses in ReshadeSourceConnection, not from a real download.
    private static readonly IReadOnlyList<string> SourceHosts = ["reshade.me", "www.reshade.me", "github.com", "api.github.com", "codeload.github.com"];
    private const string HostMessage = "{0} is not reshade.me or one of GitHub's addresses, so the launcher does not follow it.";
    private static readonly Regex SetupName = new(@"ReShade_Setup_(\d{1,4}\.\d{1,4}\.\d{1,4})\.exe", RegexOptions.CultureInvariant);
    private static readonly Regex CommitPattern = new("^[0-9a-f]{40}$", RegexOptions.CultureInvariant);
    private static readonly JsonDocumentOptions DocumentOptions = new() { MaxDepth = 16 };
    private const string NoVersionMessage = "The reshade.me page names no ReShade_Setup_<version>.exe, so the newest ReShade could not be found.";
    private const string NoCommitMessage = "GitHub's answer about the crosire/reshade-shaders slim branch holds no commit.";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The highest x.y.z named as ReShade_Setup_<x.y.z>.exe on the page (the "_Addon" build never matches: ".exe" must follow the version), or the sentence.
    public static (string? Version, string? Problem) VersionOfPage(byte[] page)
    {
        string text = Encoding.UTF8.GetString(page);
        SemanticVersion? best = null;
        foreach (Match match in SetupName.Matches(text))
        {
            (SemanticVersion? found, _) = SemanticVersionRules.Parse(match.Groups[1].Value);
            if (found is not null && (best is null || SemanticVersionRules.Compare(found, best) > 0))
            {
                best = found;
            }
        }
        return best is null ? (null, NoVersionMessage) : (SemanticVersionRules.TextOf(best), null);
    }

    // The 40-hex commit of GitHub's GET /repos/{owner}/{repo}/branches/{branch} answer ({"commit": {"sha": ...}}), or the sentence.
    public static (string? Commit, string? Problem) CommitOfBranch(byte[] json)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(json, DocumentOptions);
            bool found = document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("commit", out JsonElement commit)
                && commit.ValueKind == JsonValueKind.Object && commit.TryGetProperty("sha", out JsonElement sha) && sha.ValueKind == JsonValueKind.String;
            string? text = found ? document.RootElement.GetProperty("commit").GetProperty("sha").GetString()?.ToLowerInvariant() : null;
            return text is not null && CommitPattern.IsMatch(text) ? (text, null) : (null, NoCommitMessage);
        }
        catch (JsonException)
        {
            return (null, NoCommitMessage);
        }
    }

    // The official setup's file name for a version ("ReShade_Setup_6.9.0.exe"); the version is only ever one VersionOfPage returned.
    public static string SetupFileName(string version) => $"ReShade_Setup_{version}.exe";

    // True when the newest found is newer than what the launcher installed: a higher version, or another shaders commit.
    public static bool IsNewer(ReshadeRecord? record, ReshadeRelease? latest)
    {
        if (record is null || latest is null)
        {
            return false;
        }
        (SemanticVersion? installed, _) = SemanticVersionRules.Parse(record.Version);
        (SemanticVersion? found, _) = SemanticVersionRules.Parse(latest.Version);
        bool newerVersion = installed is not null && found is not null && SemanticVersionRules.Compare(found, installed) > 0;
        return newerVersion || !string.Equals(latest.ShadersCommit, record.ShadersCommit, StringComparison.OrdinalIgnoreCase);
    }

    // The daily check is due when nothing was checked yet, a day has passed, or the last check claims a time more than a day ahead (a clock moved back).
    public static bool CheckDue(ReshadeRelease? latest, DateTimeOffset now)
    {
        return latest is null || now - latest.CheckedUtc >= CheckEvery || latest.CheckedUtc - now > CheckEvery;
    }

    // One redirect hop of a ReShade download: the repository rule (https only, http only on this computer, no https to http, an internet source never
    // reaches this computer or a private network, a local one never leaves it).
    public static string? RedirectProblem(Uri origin, Uri target) => RepositoryAddressRules.RedirectProblem(origin, target);

    // A redirect's Location (fix stage, 2026-12-13): ReShade publishes no checksums, so the host is the only anchor; an internet source may lead only to
    // reshade.me or GitHub's hosts for the shaders, never to an address written as numbers. This computer (the tests) is judged by RedirectProblem alone.
    public static string? LocationProblem(Uri origin, Uri target) => RepositoryAddressRules.IsLoopback(target) || SourceHosts.Contains(RepositoryAddressRules.HostOf(target))
        ? null : string.Format(System.Globalization.CultureInfo.InvariantCulture, HostMessage, target.Host);

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/ReshadeActions.cs, launcher/Core/Actions/ReshadeInstallActions.cs,
    // launcher/Core/Actions/ReshadeDownloadActions.cs and launcher/Tests/Rules/ReshadeReleaseRulesTests.cs)
}
