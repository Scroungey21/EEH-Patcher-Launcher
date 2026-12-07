// FILE: launcher/Core/Rules/LedgerRules.cs
// WHAT: Pure decisions about the restoration test ledger restoration/data/results.jsonl (BUILD_PROMPT 5.3 Save integrity, 7.5): the five save tests the Saves screen shows, the rows parsed from the file's text (one JSON object per line, bad lines skipped), and the latest row of each test, newest first.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/LedgerEntry.cs
// EDIT HERE: the test ids are IntegrityTests in SETUP (the five save tests of the concept's Save integrity panel; the rows show newest first, Latest).

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class LedgerRules
{
    public static IReadOnlyList<string> IntegrityTests { get; } =
    [
        "save.restart.persist_progress",
        "save.restart.persist_inventory",
        "save.restart.persist_currency",
        "save.kill",
        "save.reset",
    ];

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // One row per line that is a JSON object with at least "time", "test" and "passed"; other lines are skipped (the ledger is append-only and may
    // hold a half-written last line).
    public static IReadOnlyList<LedgerEntry> Parse(string text)
    {
        var rows = new List<LedgerEntry>();
        foreach (string line in text.Split('\n'))
        {
            LedgerEntry? row = ParseLine(line.Trim());
            if (row is not null)
            {
                rows.Add(row);
            }
        }
        return rows;
    }

    private static LedgerEntry? ParseLine(string line)
    {
        if (!line.StartsWith('{'))
        {
            return null;
        }
        try
        {
            LedgerEntry? row = JsonSerializer.Deserialize<LedgerEntry>(line);
            return row is { Time: not null, Test: not null } ? row with { Covers = row.Covers ?? [] } : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // The latest row (the later line wins) of each test in tests, newest first by its time (the ISO text compared as text; equal times keep the order of
    // tests); a test without a row is left out.
    public static IReadOnlyList<LedgerEntry> Latest(IReadOnlyList<LedgerEntry> rows, IReadOnlyList<string> tests)
    {
        return tests.Select(test => rows.LastOrDefault(row => row.Test == test)).OfType<LedgerEntry>()
            .OrderByDescending(row => row.Time, StringComparer.Ordinal)
            .ToList();
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/SavesActions.cs and launcher/Tests/Rules/LedgerRulesTests.cs)
}
