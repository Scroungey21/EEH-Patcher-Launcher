// FILE: launcher/Core/Connections/RepositoryConnection.cs
// WHAT: The launcher's only network access (Phase 6, BUILD_PROMPT 5.4 Browse, 6.6, 7.3; since 2026-12-13 also the optional ReShade add-on's page, branch JSON and downloads, and the launcher's own GitHub releases (with an Accept header for GitHub's API), each with its own limits and address rule): reads a mod repository's index (at most the given number of bytes, 30 s) and streams one mod download into a file with its SHA-256 computed while writing (at most the given number of bytes, cancelled after 60 s without data). One HttpClient: no automatic redirects (up to 3 followed by hand, each checked by the caller's rule before any connection), no cookies, no proxy, a 10 s connect limit; every connection checks the address the host name resolved to with the same rule, so an internet repository never reaches this computer or a private network and a local one never leaves this computer. With EEH_NETWORK_GUARD set (the tests), any connection to a host that is not this computer is refused before any name lookup or socket and written to that file.
// ROLE: Connections
// TALKS TO: launcher/Core/Shapes/TransferOutcome.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs
// EDIT HERE: the limits and sentences are the constants in SETUP; the address rule itself is launcher/Core/Rules/RepositoryAddressRules.cs RedirectProblem, passed in by launcher/Core/Actions/RepositoryActions.cs.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using EEH.Core.Shapes;

namespace EEH.Core.Connections;

public static class RepositoryConnection
{
    // The test seam of critique H6: a file path; while set, only 127.0.0.1, ::1 and localhost may be contacted, and every other attempt is refused and logged.
    public const string GuardVariable = "EEH_NETWORK_GUARD";
    private const int MaximumRedirects = 3;
    private const int BlockBytes = 81920;
    private const int DiskFullResult = unchecked((int)0x80070070);
    private const int HandleDiskFullResult = unchecked((int)0x80070027);
    private const string LocalName = "localhost";
    private const string StatusMessage = "{0} answered {1} {2}.";
    private const string NoLocationMessage = "{0} redirected without saying where to.";
    private const string TooManyMessage = "{0} redirected more than 3 times.";
    private const string TimeoutMessage = "{0} did not answer within {1} seconds.";
    private const string UnreachableMessage = "{0} could not be reached: {1}";
    private const string StoppedMessage = "the download was stopped";
    private const string GuardMessage = "The test network guard refused a connection to {0}: only this computer may be contacted during tests.";
    private const string NoRuleMessage = "The request to {0} carries no address rule, so the launcher does not connect.";
    private const string RefusedAddressMessage = "{0} resolves to {1}, which the launcher refuses: {2}";
    private static readonly TimeSpan ConnectTime = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan IndexTime = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan StallTime = TimeSpan.FromSeconds(60);
    private static readonly HttpRequestOptionsKey<Func<Uri, Uri, string?>> RuleKey = new("eeh-address-rule");
    private static readonly string UserAgent = $"EEH-Launcher/{VersionText()}";
    private static readonly HttpClient Client = CreateClient();

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    private static HttpClient CreateClient()
    {
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false, UseCookies = false, UseProxy = false, PreAuthenticate = false, AutomaticDecompression = DecompressionMethods.None,
            ConnectTimeout = ConnectTime, ConnectCallback = ConnectAsync, PooledConnectionLifetime = TimeSpan.FromMinutes(2),
        };
        return new HttpClient(handler) { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
    }

    // "major.minor.patch" of the launcher, without build metadata (no commit, no personal data).
    private static string VersionText()
    {
        string? stamp = typeof(RepositoryConnection).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        return stamp is null ? "0.0.0" : stamp.Split('+')[0];
    }

    // An index: its bytes (at most limit; the caller's rule refuses a full read as too large) and the address it was finally read from (after redirects),
    // or the plain reason (unreachable, a status other than 2xx, a refused redirect, 30 s passed). rule is RepositoryAddressRules.RedirectProblem.
    // accept (2026-12-13, GitHub's API for the launcher's own updates) is sent as the Accept header when given. locationRule (fix stage, 2026-12-13)
    // also judges every redirect's Location, never the addresses a name resolves to (a host allowlist that refuses addresses written as numbers).
    public static (byte[]? Bytes, Uri? Final, string? Problem) FetchIndex(Uri address, int limit, Func<Uri, Uri, string?> rule, CancellationToken cancellation, string? accept = null,
        Func<Uri, Uri, string?>? locationRule = null)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(IndexTime);
        try
        {
            return FetchIndexAsync(address, limit, (rule, locationRule), accept, timeout.Token).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            return (null, null, Format(TimeoutMessage, address.AbsoluteUri, IndexTime.TotalSeconds));
        }
        catch (Exception problem) when (problem is HttpRequestException or IOException or OperationCanceledException)
        {
            return (null, null, Format(UnreachableMessage, address.AbsoluteUri, ReasonOf(problem)));
        }
    }

    private static async Task<(byte[]? Bytes, Uri? Final, string? Problem)> FetchIndexAsync(Uri address, int limit, (Func<Uri, Uri, string?> Rule, Func<Uri, Uri, string?>? Location) rules, string? accept, CancellationToken cancellation)
    {
        (HttpResponseMessage? response, Uri final, string? problem) = await SendAsync(address, rules, cancellation, accept);
        if (response is null)
        {
            return (null, null, problem);
        }
        using (response)
        {
            await using Stream body = await response.Content.ReadAsStreamAsync(cancellation);
            using var bytes = new MemoryStream();
            byte[] block = new byte[BlockBytes];
            for (int read = -1; read != 0 && bytes.Length < limit;)
            {
                read = await body.ReadAsync(block.AsMemory(0, (int)Math.Min(block.Length, limit - bytes.Length)), cancellation);
                bytes.Write(block, 0, read);
            }
            DataFolderConnection.AppendLogLine($"RepositoryConnection.FetchIndex: read {bytes.Length} bytes from {final.AbsoluteUri}");
            return (bytes.ToArray(), final, null);
        }
    }

    // One download streamed into destination (created new; deleted again on anything but Ok): at most limit bytes are read (the caller passes the listed
    // size plus one, so a larger file shows as larger), the upper-case SHA-256 computed while writing, flushed to the disk. received gets the bytes so far.
    // locationRule as in FetchIndex.
    public static TransferOutcome Download(Uri address, long limit, string destination, Func<Uri, Uri, string?> rule, Action<long>? received, CancellationToken cancellation,
        Func<Uri, Uri, string?>? locationRule = null)
    {
        TransferOutcome outcome;
        try
        {
            outcome = DownloadAsync(address, limit, destination, (rule, locationRule), received, cancellation).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            outcome = new TransferOutcome(false, 0, null, Cancelled: true, Problem: StoppedMessage);
        }
        catch (OperationCanceledException)
        {
            outcome = new TransferOutcome(false, 0, null, Problem: Format(TimeoutMessage, address.AbsoluteUri, StallTime.TotalSeconds));
        }
        catch (Exception problem) when (problem is HttpRequestException or IOException or UnauthorizedAccessException)
        {
            bool full = problem.HResult is DiskFullResult or HandleDiskFullResult;
            outcome = new TransferOutcome(false, 0, null, DiskFull: full, Problem: Format(UnreachableMessage, address.AbsoluteUri, ReasonOf(problem)));
        }
        if (!outcome.Ok)
        {
            FileSystemConnection.DeleteQuietly(destination);
        }
        DataFolderConnection.AppendLogLine($"RepositoryConnection.Download: {address.AbsoluteUri}: {(outcome.Ok ? $"{outcome.Size} bytes, SHA-256 {outcome.Sha256}" : outcome.Problem)}");
        return outcome;
    }

    private static async Task<TransferOutcome> DownloadAsync(Uri address, long limit, string destination, (Func<Uri, Uri, string?> Rule, Func<Uri, Uri, string?>? Location) rules, Action<long>? received, CancellationToken cancellation)
    {
        using var stall = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        stall.CancelAfter(StallTime);
        (HttpResponseMessage? response, _, string? problem) = await SendAsync(address, rules, stall.Token);
        if (response is null)
        {
            return new TransferOutcome(false, 0, null, Problem: problem);
        }
        using (response)
        {
            await using Stream body = await response.Content.ReadAsStreamAsync(stall.Token);
            await using var file = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, BlockBytes, FileOptions.Asynchronous);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long total = await StreamAsync(body, file, hash, limit, stall, received);
            file.Flush(flushToDisk: true);
            return new TransferOutcome(true, total, Convert.ToHexString(hash.GetHashAndReset()));
        }
    }

    // The body into the file and the hash, block by block, until it ends or limit bytes were read; each block restarts the 60 s stall limit.
    private static async Task<long> StreamAsync(Stream body, FileStream file, IncrementalHash hash, long limit, CancellationTokenSource stall, Action<long>? received)
    {
        byte[] block = new byte[BlockBytes];
        long total = 0;
        for (int read = -1; read != 0 && total < limit;)
        {
            read = await body.ReadAsync(block.AsMemory(0, (int)Math.Min(block.Length, limit - total)), stall.Token);
            await file.WriteAsync(block.AsMemory(0, read), stall.Token);
            hash.AppendData(block, 0, read);
            total += read;
            stall.CancelAfter(StallTime);
            received?.Invoke(total);
        }
        return total;
    }

    // GET with redirects followed by hand: each Location is made absolute and must pass rule(from, to) and the location rule before it is requested; at
    // most 3. The response (2xx only, headers read, body not yet) and the address it came from, or the reason.
    private static async Task<(HttpResponseMessage? Response, Uri Final, string? Problem)> SendAsync(Uri address, (Func<Uri, Uri, string?> Rule, Func<Uri, Uri, string?>? Location) rules, CancellationToken cancellation, string? accept = null)
    {
        (Func<Uri, Uri, string?> rule, Func<Uri, Uri, string?>? locationRule) = rules;
        Uri current = address;
        for (int hop = 0; ; hop++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, current);
            request.Options.Set(RuleKey, rule);
            request.Headers.UserAgent.ParseAdd(UserAgent);
            if (accept is not null)
            {
                request.Headers.Accept.ParseAdd(accept);
            }
            HttpResponseMessage response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellation);
            int status = (int)response.StatusCode;
            if (status is < 300 or > 399)
            {
                string? refused = response.IsSuccessStatusCode ? null : Format(StatusMessage, current.AbsoluteUri, status, response.ReasonPhrase ?? string.Empty);
                return refused is null ? (response, current, null) : (Disposed(response), current, refused);
            }
            Uri? target = response.Headers.Location is { } location ? (location.IsAbsoluteUri ? location : new Uri(current, location)) : null;
            response.Dispose();
            string? problem = target is null ? Format(NoLocationMessage, current.AbsoluteUri) : hop >= MaximumRedirects ? Format(TooManyMessage, address.AbsoluteUri) : rule(current, target) ?? locationRule?.Invoke(current, target);
            DataFolderConnection.AppendLogLine($"RepositoryConnection.SendAsync: {current.AbsoluteUri} redirected to {target?.AbsoluteUri ?? "nowhere"}: {problem ?? "followed"}");
            if (problem is not null)
            {
                return (null, current, problem);
            }
            current = target!;
        }
    }

    private static HttpResponseMessage? Disposed(HttpResponseMessage response)
    {
        response.Dispose();
        return null;
    }

    // Every new connection: the test guard first (no name lookup for a refused host), then the host's addresses, each checked with the request's rule as if
    // the request had been redirected to that address; the first allowed address that answers is used.
    private static async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken cancellation)
    {
        DnsEndPoint target = context.DnsEndPoint;
        if (GuardRefuses(target.Host, target.Port, Environment.GetEnvironmentVariable(GuardVariable)))
        {
            throw new HttpRequestException(Format(GuardMessage, target.Host));
        }
        Uri origin = context.InitialRequestMessage.RequestUri!;
        if (!context.InitialRequestMessage.Options.TryGetValue(RuleKey, out Func<Uri, Uri, string?>? rule))
        {
            throw new HttpRequestException(Format(NoRuleMessage, origin.AbsoluteUri));
        }
        IPAddress[] addresses = await Dns.GetHostAddressesAsync(target.Host, cancellation);
        IReadOnlyList<IPAddress> allowed = addresses.Where(address => rule(origin, AddressUri(origin, address)) is null).ToList();
        if (allowed.Count == 0)
        {
            string reason = addresses.Length == 0 ? "no address" : rule(origin, AddressUri(origin, addresses[0]))!;
            throw new HttpRequestException(Format(RefusedAddressMessage, target.Host, string.Join(", ", addresses.Select(address => address.ToString())), reason));
        }
        return await OpenAsync(allowed, target.Port, cancellation);
    }

    // A TCP connection to the first of the addresses that accepts it (the last failure is thrown when none does).
    private static async Task<Stream> OpenAsync(IReadOnlyList<IPAddress> addresses, int port, CancellationToken cancellation)
    {
        SocketException? last = null;
        foreach (IPAddress address in addresses)
        {
            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(new IPEndPoint(address, port), cancellation);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch (SocketException problem)
            {
                socket.Dispose();
                last = problem;
            }
        }
        throw last ?? new SocketException((int)SocketError.HostNotFound);
    }

    // The resolved address written as an address of the same scheme ("https://[2001:db8::1]/"), so the address rule judges it like any host; an IPv4
    // address written as IPv6 becomes plain IPv4, and an IPv6 zone is dropped (fe80:: stays link-local, which the rule refuses).
    private static Uri AddressUri(Uri origin, IPAddress address)
    {
        IPAddress plain = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
        string host = plain.AddressFamily == AddressFamily.InterNetworkV6 ? $"[{new IPAddress(plain.GetAddressBytes())}]" : plain.ToString();
        return new Uri($"{origin.Scheme}://{host}/");
    }

    // The test guard (critique H6): with a guard file named, a host that is not literally this computer (127.0.0.0/8, ::1, localhost) is refused and one
    // line "host:port" is appended to the file; without one, nothing is refused. Public so the tests can check the guard itself with their own file.
    public static bool GuardRefuses(string host, int port, string? guardFile)
    {
        string bare = host.Trim('[', ']');
        bool local = string.Equals(bare, LocalName, StringComparison.OrdinalIgnoreCase) || (IPAddress.TryParse(bare, out IPAddress? parsed) && IPAddress.IsLoopback(parsed));
        if (string.IsNullOrEmpty(guardFile) || local)
        {
            return false;
        }
        try
        {
            File.AppendAllText(guardFile, $"{host}:{port}\n");
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"RepositoryConnection.GuardRefuses: could not write {guardFile}: {problem.Message}");
        }
        return true;
    }

    private static string ReasonOf(Exception problem) => problem.InnerException is { } inner ? $"{problem.Message} ({inner.Message})" : problem.Message;

    private static string Format(string pattern, params object[] values) => string.Format(CultureInfo.InvariantCulture, pattern, values);

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/RepositoryActions.cs, the ReShade download actions and the launcher update actions; the guard by launcher/Tests/NetworkGuard.cs and the tests)
}
