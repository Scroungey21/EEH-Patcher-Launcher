// FILE: launcher/Core/Actions/HealthActions.cs
// WHAT: Reports the core version, local platform benchmarks, published project summaries and shared restoration issues.
// ROLE: Actions
// TALKS TO: launcher/Core/Shapes/ActionResult.cs, launcher/Core/Actions/InstallActions.cs, launcher/Core/Connections/HealthEvidenceConnection.cs, launcher/Core/Rules/HealthRules.cs, launcher/Core/Shapes/HealthBenchmark.cs, launcher/Core/Shapes/HealthIssue.cs, launcher/Core/Shapes/HealthReport.cs, launcher/Core/Shapes/Install.cs, launcher/Core/Shapes/ErrorCode.cs
// EDIT HERE: the version number itself is <Version> in launcher/Directory.Build.props (one version for every project since Phase 6, H9); the health checks of Phase 8 join this file.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Reflection;
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

public static class HealthActions
{
    private const string VersionKey = "version";
    private const string UnknownVersion = "unknown";
    public const string ReportKey = "health";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The core version is the informational version stamped into this assembly at build time (2026-12-13: the user's syntax, "0.0.3a"; anything
    // after a '+' dropped).
    public static string CoreVersion =>
        (typeof(HealthActions).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? UnknownVersion).Split('+')[0];

    public static ActionResult GetVersion() => ActionResult.Success(new Dictionary<string, object?> { [VersionKey] = CoreVersion });

    public static ActionResult Read(string? path)
    {
        ActionResult detected = InstallActions.Detect(path);
        if (!detected.Ok && (path is not null || detected.Error?.Code != ErrorCode.InstallNotFound))
        {
            return detected;
        }
        string? restoration = detected.Ok ? ((Install)detected.Data![InstallActions.InstallKey]!).RestorationFolder : null;
        var benchmarkFile = HealthEvidenceConnection.Benchmark(restoration);
        var androidFile = HealthEvidenceConnection.AndroidBenchmark(restoration);
        var issuesFile = HealthEvidenceConnection.Issues(restoration);
        HealthBenchmark? benchmark = benchmarkFile.Bytes is { } benchmarkBytes ? HealthRules.ReadBenchmark(benchmarkBytes) : null;
        HealthBenchmark? android = androidFile.Bytes is { } androidBytes ? HealthRules.ReadBenchmark(androidBytes, "android") : null;
        IReadOnlyList<HealthIssue>? issues = issuesFile.Bytes is { } issuesBytes ? HealthRules.ReadOpenIssues(issuesBytes) : null;
        var ledger = HealthEvidenceConnection.Ledger(restoration);
        var (windowsUpdated, androidUpdated) = ledger is { } evidence
            ? HealthRules.LatestLedgerUpdates(evidence.Tail, evidence.Whole) : default;
        if (windowsUpdated is null && androidUpdated is null && ledger is { Whole: true })
        {
            // Older Windows reports could only compare the legacy ledger's file timestamp.
            windowsUpdated = HealthEvidenceConnection.LedgerWrittenUtc(restoration);
        }
        var report = new HealthReport(HealthRules.State(benchmarkFile.Present, benchmark is not null),
            HealthRules.State(issuesFile.Present, issues is not null), benchmark,
            HealthRules.LedgerIsNewer(benchmark, windowsUpdated), issues ?? [],
            HealthRules.State(androidFile.Present, android is not null), android, HealthRules.LedgerIsNewer(android, androidUpdated),
            ReadPublished("windows"), ReadPublished("android"));
        return ActionResult.Success(new Dictionary<string, object?> { [ReportKey] = report });
    }

    private static HealthBenchmark? ReadPublished(string platform) => HealthEvidenceConnection.PublishedBenchmark(platform) is { } bytes
        ? HealthRules.ReadBenchmark(bytes, platform) : null;

    // ===== 3. RUN: what executes when this file is used =====
    // (none: actions run only when a screen or the CLI calls them)
}
