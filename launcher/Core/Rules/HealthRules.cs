// FILE: launcher/Core/Rules/HealthRules.cs
// WHAT: Validates platform benchmark snapshots and selects recent ledger updates and open issue summaries.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/HealthBenchmark.cs, launcher/Core/Shapes/HealthCategory.cs, launcher/Core/Shapes/HealthEvidenceState.cs, launcher/Core/Shapes/HealthIssue.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text;
using System.Text.Json;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class HealthRules
{
    private const int MaximumCategories = 64;
    private const int MaximumIssues = 4096;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static HealthBenchmark? ReadBenchmark(ReadOnlyMemory<byte> bytes, string platform = "windows") =>
        Parse(bytes, root => BenchmarkOf(root, platform));

    public static IReadOnlyList<HealthIssue>? ReadOpenIssues(ReadOnlyMemory<byte> bytes) => Parse(bytes, IssuesOf);

    public static HealthEvidenceState State(bool exists, bool parsed) => parsed
        ? HealthEvidenceState.Available : exists ? HealthEvidenceState.Invalid : HealthEvidenceState.Missing;

    public static bool LedgerIsNewer(HealthBenchmark? benchmark, DateTimeOffset? ledgerWrittenUtc) =>
        benchmark is not null && ledgerWrittenUtc is { } written && written - benchmark.Time >= TimeSpan.FromSeconds(1);

    public static (DateTimeOffset? Windows, DateTimeOffset? Android) LatestLedgerUpdates(ReadOnlyMemory<byte> bytes, bool whole)
    {
        string[] lines = Encoding.UTF8.GetString(bytes.Span).Split('\n');
        DateTimeOffset? windows = null;
        DateTimeOffset? android = null;
        // A bounded tail may begin inside an incomplete JSON record.
        foreach (string line in lines.Skip(whole ? 0 : 1))
        {
            var (platform, time) = ReadLedgerUpdate(line);
            if (time is null)
            {
                continue;
            }
            if (platform == "windows" && (windows is null || time > windows))
            {
                windows = time;
            }
            if (platform == "android" && (android is null || time > android))
            {
                android = time;
            }
        }
        return (windows, android);
    }

    private static (string? Platform, DateTimeOffset? Time) ReadLedgerUpdate(string line)
    {
        try
        {
            using var document = JsonDocument.Parse(line.TrimStart('\uFEFF'));
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("time", out JsonElement stamp) ||
                stamp.ValueKind != JsonValueKind.String || !stamp.TryGetDateTimeOffset(out DateTimeOffset time))
            {
                return default;
            }
            // Ledger records predating Android support belonged to Windows.
            string? platform = !root.TryGetProperty("platform", out JsonElement value) ? "windows" :
                value.ValueKind == JsonValueKind.String ? value.GetString() : null;
            return (platform, time);
        }
        catch (JsonException)
        {
            return default;
        }
    }

    private static HealthBenchmark BenchmarkOf(JsonElement root, string platform)
    {
        if (root.TryGetProperty("platform", out JsonElement declared) &&
            (declared.ValueKind != JsonValueKind.String || declared.GetString() != platform))
        {
            throw new FormatException("The benchmark belongs to another platform.");
        }
        var time = root.GetProperty("time").GetDateTimeOffset();
        int failures = root.GetProperty("failures").GetInt32();
        if (failures < 0)
        {
            throw new FormatException("The known failure count is negative.");
        }
        return new HealthBenchmark(time, Percentage(root, "overall"), Percentage(root, "weighted_coverage"),
            failures, CategoriesOf(root.GetProperty("categories")));
    }

    private static IReadOnlyList<HealthCategory> CategoriesOf(JsonElement categories)
    {
        var rows = new List<HealthCategory>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (JsonProperty category in categories.EnumerateObject())
        {
            if (rows.Count == MaximumCategories || !names.Add(category.Name) || string.IsNullOrWhiteSpace(category.Name))
            {
                throw new FormatException("The benchmark has invalid category keys.");
            }
            var row = new HealthCategory(category.Name, RequiredText(category.Value, "title"),
                Percentage(category.Value, "score"), Percentage(category.Value, "weight"));
            rows.Add(row);
        }
        return rows.Count > 0 ? rows : throw new FormatException("The benchmark has no category rows.");
    }

    private static IReadOnlyList<HealthIssue> IssuesOf(JsonElement root)
    {
        JsonElement issues = root.GetProperty("issues");
        if (issues.GetArrayLength() > MaximumIssues)
        {
            throw new FormatException("The issue file has too many entries.");
        }
        return issues.EnumerateArray()
            .Where(issue => string.Equals(RequiredText(issue, "state"), "open", StringComparison.OrdinalIgnoreCase))
            .Select(issue => new HealthIssue(RequiredText(issue, "id"), RequiredText(issue, "title"), RequiredText(issue, "severity")))
            .ToArray();
    }

    private static decimal Percentage(JsonElement row, string name)
    {
        decimal value = row.GetProperty(name).GetDecimal();
        return value is >= 0 and <= 100 ? value : throw new FormatException($"The {name} percentage is outside 0–100.");
    }

    private static string RequiredText(JsonElement row, string name)
    {
        string? value = row.GetProperty(name).GetString()?.Trim();
        return !string.IsNullOrEmpty(value) && value.Length <= 512 ? value : throw new FormatException($"The {name} text is missing or too long.");
    }

    private static T? Parse<T>(ReadOnlyMemory<byte> bytes, Func<JsonElement, T> read) where T : class
    {
        try
        {
            if (bytes.Span.StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }))
            {
                bytes = bytes[3..];
            }
            using var document = JsonDocument.Parse(bytes);
            return read(document.RootElement);
        }
        catch (Exception error) when (error is JsonException or FormatException or InvalidOperationException or KeyNotFoundException)
        {
            return null;
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // Called by the health action after bounded file reads.
}
