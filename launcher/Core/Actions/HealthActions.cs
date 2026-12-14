// FILE: launcher/Core/Actions/HealthActions.cs
// WHAT: The Health action group; for now it holds the one action Phase 0 needs, reporting the core version.
// ROLE: Actions
// TALKS TO: launcher/Core/Shapes/ActionResult.cs, launcher/Core/Actions/InstallActions.cs, launcher/Core/Connections/HealthEvidenceConnection.cs, launcher/Core/Rules/HealthRules.cs, launcher/Core/Shapes/HealthBenchmark.cs, launcher/Core/Shapes/HealthIssue.cs, launcher/Core/Shapes/HealthReport.cs, launcher/Core/Shapes/Install.cs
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
        if (!detected.Ok)
        {
            return detected;
        }
        var install = (Install)detected.Data![InstallActions.InstallKey]!;
        string? restoration = install.RestorationFolder;
        var benchmarkFile = HealthEvidenceConnection.Benchmark(restoration);
        var issuesFile = HealthEvidenceConnection.Issues(restoration);
        HealthBenchmark? benchmark = benchmarkFile.Bytes is { } benchmarkBytes ? HealthRules.ReadBenchmark(benchmarkBytes) : null;
        IReadOnlyList<HealthIssue>? issues = issuesFile.Bytes is { } issuesBytes ? HealthRules.ReadOpenIssues(issuesBytes) : null;
        var report = new HealthReport(HealthRules.State(benchmarkFile.Present, benchmark is not null),
            HealthRules.State(issuesFile.Present, issues is not null), benchmark,
            HealthRules.LedgerIsNewer(benchmark, HealthEvidenceConnection.LedgerWrittenUtc(restoration)), issues ?? []);
        return ActionResult.Success(new Dictionary<string, object?> { [ReportKey] = report });
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: actions run only when a screen or the CLI calls them)
}
