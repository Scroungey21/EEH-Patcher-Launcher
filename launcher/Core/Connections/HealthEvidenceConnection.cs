// FILE: launcher/Core/Connections/HealthEvidenceConnection.cs
// WHAT: Reads local benchmark snapshots, shared issues, recent test-ledger evidence and embedded public benchmark summaries.
// ROLE: Connections
// TALKS TO: launcher/Core/Connections/FileSystemConnection.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.IO;

namespace EEH.Core.Connections;

internal static class HealthEvidenceConnection
{
    private const int MaximumReportBytes = 2 * 1024 * 1024;
    private const string ReportFolder = "data";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static (bool Present, byte[]? Bytes) Benchmark(string? restoration) => Read(restoration, "benchmark_latest.json");

    public static (bool Present, byte[]? Bytes) AndroidBenchmark(string? restoration) => Read(restoration, "benchmark_latest.android.json");

    public static (bool Present, byte[]? Bytes) Issues(string? restoration) => Read(restoration, "issues.json");

    public static byte[]? PublishedBenchmark(string platform)
    {
        using Stream? stream = typeof(HealthEvidenceConnection).Assembly.GetManifestResourceStream($"HealthSnapshots/{platform}.json");
        if (stream is null || stream.Length > MaximumReportBytes)
        {
            return null;
        }
        var bytes = new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    public static (byte[] Tail, bool Whole)? Ledger(string? restoration)
    {
        if (restoration is null)
        {
            return null;
        }
        var read = FileSystemConnection.ReadEnd(Path.Combine(restoration, ReportFolder, "results.jsonl"), MaximumReportBytes);
        return read is { } evidence ? (evidence.Tail, evidence.Whole) : null;
    }

    public static DateTimeOffset? LedgerWrittenUtc(string? restoration) =>
        restoration is null ? null : FileSystemConnection.WrittenUtc(Path.Combine(restoration, ReportFolder, "results.jsonl"));

    private static (bool Present, byte[]? Bytes) Read(string? restoration, string name)
    {
        if (restoration is null)
        {
            return (false, null);
        }
        string path = Path.Combine(restoration, ReportFolder, name);
        var read = FileSystemConnection.ReadEnd(path, MaximumReportBytes);
        return read is { Whole: true } ? (true, read.Value.Tail) : (read is not null || FileSystemConnection.Exists(path), null);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // Observes the selected install only when Health is opened or refreshed.
}
