// FILE: launcher/Core/Rules/RepositoryAddressRules.cs
// WHAT: Which web addresses the launcher may fetch for mod repositories (BUILD_PROMPT 7.3): https only, plain http only for this computer written as 127.0.0.1, [::1] or localhost, no user name or password in the address, no fragment; a download address resolved against the index address; redirects never from https to http, never off this computer for a local repository, and never from the internet to this computer or a private network. Pure: System.Uri and strings only, no name lookups.
// ROLE: Rules
// TALKS TO: nothing
// EDIT HERE: the private ranges are PrivateFourRanges and the IPv6 checks in IsPrivateSixHost.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;

namespace EEH.Core.Rules;

public static class RepositoryAddressRules
{
    public const int MaximumAddressLength = 2048;
    // IPv4 blocks (first address as four numbers, prefix length) that are this computer, a private network, link-local, carrier-grade NAT or "this network".
    private static readonly IReadOnlyList<(uint Start, int Prefix)> PrivateFourRanges =
    [
        (0x00000000, 8), (0x0A000000, 8), (0x7F000000, 8), (0x64400000, 10), (0xA9FE0000, 16), (0xAC100000, 12), (0xC0A80000, 16),
    ];
    // Plain http is allowed only for these literal hosts: other names under .localhost or other 127/8 addresses are this computer too (so never a
    // target for an internet repository), but only these are certain to stay on it.
    private static readonly IReadOnlyList<string> PlainHttpHosts = ["127.0.0.1", "::1", "localhost"];
    private const string LocalName = "localhost";
    private const string LocalSuffix = ".localhost";
    private const string EmptyMessage = "The repository address is empty.";
    private const string LongMessage = "The repository address is longer than 2048 characters.";
    private const string NotAbsoluteMessage = "{0} is not a full web address (it must start with https://).";
    private const string SchemeMessage = "{0} is not https. Repositories must use https; plain http is allowed only for this computer (127.0.0.1, [::1] or localhost).";
    private const string UserMessage = "{0} holds a user name or password; the launcher never sends one.";
    private const string FragmentMessage = "{0} holds a # part, which the launcher does not use.";
    private const string DowngradeMessage = "{0} redirected from https to plain http, which the launcher refuses.";
    private const string OffLocalMessage = "{0} would lead from this computer to {1}, which the launcher refuses.";
    private const string IntoLocalMessage = "{0} points at this computer or a private network ({1}), which a repository on the internet may not do.";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The address as typed, checked: absolute, https (or http for this computer), no user name or password, no fragment. Returns the parsed
    // address or the sentence.
    public static (Uri? Address, string? Problem) Parse(string? text)
    {
        string trimmed = (text ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            return (null, EmptyMessage);
        }
        if (trimmed.Length > MaximumAddressLength)
        {
            return (null, LongMessage);
        }
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out Uri? address) || address.IsFile || address.IsUnc)
        {
            return (null, Format(NotAbsoluteMessage, trimmed));
        }
        string? problem = AddressProblem(address);
        return problem is null ? (address, null) : (null, problem);
    }

    // The scheme, user and fragment rules for any address the launcher fetches (index, download or redirect target), or null.
    public static string? AddressProblem(Uri address)
    {
        bool https = address.Scheme == Uri.UriSchemeHttps;
        bool localHttp = address.Scheme == Uri.UriSchemeHttp && PlainHttpHosts.Contains(HostOf(address));
        return !https && !localHttp ? Format(SchemeMessage, address.OriginalString)
            : address.UserInfo.Length > 0 ? Format(UserMessage, address.OriginalString)
            : address.Fragment.Length > 0 ? Format(FragmentMessage, address.OriginalString)
            : null;
    }

    // A download address from the index ("url"), absolute or relative to the index address, then checked like the index address and against
    // where the index lives. Returns the address or the sentence.
    public static (Uri? Address, string? Problem) ResolveDownload(Uri index, string written)
    {
        if (string.IsNullOrWhiteSpace(written) || !Uri.TryCreate(index, written.Trim(), out Uri? address) || address.IsFile || address.IsUnc)
        {
            return (null, Format(NotAbsoluteMessage, written));
        }
        string? problem = AddressProblem(address) ?? TargetProblem(index, address);
        return problem is null ? (address, null) : (null, problem);
    }

    // One redirect hop from origin to target, or null when it may be followed: the target passes AddressProblem, https never goes to http,
    // a local repository stays on this computer, an internet repository never reaches this computer or a private network.
    public static string? RedirectProblem(Uri origin, Uri target)
    {
        if (origin.Scheme == Uri.UriSchemeHttps && target.Scheme == Uri.UriSchemeHttp)
        {
            return Format(DowngradeMessage, origin.OriginalString);
        }
        return AddressProblem(target) ?? TargetProblem(origin, target);
    }

    private static string? TargetProblem(Uri origin, Uri target)
    {
        if (IsLoopback(origin))
        {
            return IsLoopback(target) ? null : Format(OffLocalMessage, origin.OriginalString, target.Host);
        }
        return IsPrivate(target) ? Format(IntoLocalMessage, target.OriginalString, target.Host) : null;
    }

    // This computer: localhost (and *.localhost), 127.0.0.0/8, ::1, and those written as IPv4-mapped IPv6.
    public static bool IsLoopback(Uri address)
    {
        string host = HostOf(address);
        return host == LocalName || host.EndsWith(LocalSuffix, StringComparison.Ordinal) || host == "::1"
            || (FourOf(MappedFour(host) ?? host) is { } four && four >> 24 == 127);
    }

    // This computer or any private, link-local, carrier-grade NAT or unspecified address, by the host text only (names other than localhost are
    // not resolved here; the download connection checks the connected address).
    public static bool IsPrivate(Uri address)
    {
        string host = HostOf(address);
        if (IsLoopback(address))
        {
            return true;
        }
        if (FourOf(MappedFour(host) ?? host) is { } four)
        {
            return PrivateFourRanges.Any(range => four >> (32 - range.Prefix) == range.Start >> (32 - range.Prefix));
        }
        return host.Contains(':') && IsPrivateSixHost(host);
    }

    // ::, ::1, unique local fc00::/7, link-local fe80::/10.
    private static bool IsPrivateSixHost(string host)
    {
        if (host is "::" or "::1")
        {
            return true;
        }
        string first = host.Split(':')[0];
        int value = first.Length is > 0 and <= 4 && int.TryParse(first, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int parsed) ? parsed : -1;
        return value >= 0 && ((value & 0xFE00) == 0xFC00 || (value & 0xFFC0) == 0xFE80);
    }

    // The host in lower case without IPv6 brackets, a zone or a trailing dot ("localhost." is localhost).
    public static string HostOf(Uri address)
    {
        string host = address.Host.Trim('[', ']').TrimEnd('.').ToLowerInvariant();
        int zone = host.IndexOf('%');
        return zone < 0 ? host : host[..zone];
    }

    // An IPv4 address written as IPv6, as dotted IPv4 text, or null: IPv4-mapped "::ffff:a.b.c.d" or "::ffff:xxxx:yyyy", and (review finding 35) the
    // deprecated IPv4-compatible ::/96 "::a.b.c.d" or "::xxxx:yyyy" (Uri writes [::127.0.0.1] as ::7f00:1), so neither hides 127/8 or a private range.
    private static string? MappedFour(string host)
    {
        const string Mapped = "::ffff:";
        const string Compatible = "::";
        string? rest = host.StartsWith(Mapped, StringComparison.Ordinal) ? host[Mapped.Length..]
            : host.StartsWith(Compatible, StringComparison.Ordinal) ? host[Compatible.Length..] : null;
        string[] halves = rest?.Split(':') ?? [];
        if (rest is null || rest.Contains('.') || halves.Length != 2)
        {
            return rest is not null && rest.Contains('.') ? rest : null;
        }
        bool read = halves.All(half => half.Length is > 0 and <= 4) & int.TryParse(halves[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int high)
            & int.TryParse(halves[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int low);
        return read ? string.Join('.', high >> 8, high & 0xFF, low >> 8, low & 0xFF) : null;
    }

    // Dotted IPv4 text (four decimal parts 0-255) as one number, or null.
    private static uint? FourOf(string host)
    {
        string[] parts = host.Split('.');
        if (parts.Length != 4)
        {
            return null;
        }
        uint value = 0;
        foreach (string part in parts)
        {
            if (part.Length is 0 or > 3 || !part.All(char.IsAsciiDigit) || !uint.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out uint number) || number > 255)
            {
                return null;
            }
            value = (value << 8) | number;
        }
        return value;
    }

    private static string Format(string pattern, params object[] values) => string.Format(CultureInfo.InvariantCulture, pattern, values);

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Rules/RepositoryRules.cs, the repository connection and launcher/Tests/Rules/RepositoryAddressRulesTests.cs)
}
