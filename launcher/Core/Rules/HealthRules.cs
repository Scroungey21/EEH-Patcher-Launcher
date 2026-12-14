// FILE: launcher/Core/Rules/HealthRules.cs
// WHAT: Validates a benchmark snapshot and selects open issue summaries from restoration evidence.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/HealthBenchmark.cs, launcher/Core/Shapes/HealthCategory.cs, launcher/Core/Shapes/HealthEvidenceState.cs, launcher/Core/Shapes/HealthIssue.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class HealthRules
{
    private const int MaximumCategories = 64;
    private const int MaximumIssues = 4096;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static HealthBenchmark? ReadBenchmark(ReadOnlyMemory<byte> bytes) => Parse(bytes, BenchmarkOf);

    public static IReadOnlyList<HealthIssue>? ReadOpenIssues(ReadOnlyMemory<byte> bytes) => Parse(bytes, IssuesOf);

    public static HealthEvidenceState State(bool exists, bool parsed) => parsed
        ? HealthEvidenceState.Available : exists ? HealthEvidenceState.Invalid : HealthEvidenceState.Missing;

    public static bool LedgerIsNewer(HealthBenchmark? benchmark, DateTimeOffset? ledgerWrittenUtc) =>
        benchmark is not null && ledgerWrittenUtc is { } written && written - benchmark.Time >= TimeSpan.FromSeconds(1);

    private static HealthBenchmark BenchmarkOf(JsonElement root)
    {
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
