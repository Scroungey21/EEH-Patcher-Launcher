// FILE: launcher/Tests/Rules/LedgerRulesTests.cs
// WHAT: Tests the ledger rules: the five save tests in the concept's order, rows parsed from results.jsonl text (bad, partial and non-object lines skipped, covers defaulted), and the latest row of each test (the later line wins, a test without a row left out), newest first.
// ROLE: Tests
// TALKS TO: launcher/Core/Rules/LedgerRules.cs, launcher/Core/Shapes/LedgerEntry.cs

using EEH.Core.Rules;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public class LedgerRulesTests
{
    private const string Text =
        "{\"time\":\"2026-12-01T10:00:00\",\"test\":\"save.kill\",\"passed\":false,\"covers\":[\"a\"]}\n" +
        "not json\n" +
        "\n" +
        "[1,2]\n" +
        "{\"test\":\"save.reset\",\"passed\":true}\n" +
        "{\"time\":\"2026-12-02T10:00:00\",\"test\":\"save.reset\",\"passed\":true,\"run\":\"r1\",\"extra\":5}\r\n" +
        "{\"time\":\"2026-12-03T10:00:00\",\"test\":\"save.kill\",\"passed\":true}\n" +
        "{\"time\":\"2026-12-04T10:00:00\",\"test\":\"other.test\",\"passed\":true}\n" +
        "{\"time\":\"2026-12-05T10:00:00\",\"test\":\"save.restart.persist_progress\",\"pas";

    [Fact]
    public void TheFiveSaveTestsAreInTheConceptsOrder()
    {
        Assert.Equal(["save.restart.persist_progress", "save.restart.persist_inventory", "save.restart.persist_currency", "save.kill", "save.reset"], LedgerRules.IntegrityTests);
    }

    [Fact]
    public void OnlyCompleteObjectRowsAreParsed()
    {
        IReadOnlyList<LedgerEntry> rows = LedgerRules.Parse(Text);
        Assert.Equal(["save.kill", "save.reset", "save.kill", "other.test"], rows.Select(row => row.Test));
        Assert.Equal(["a"], rows[0].Covers);
        Assert.Empty(rows[1].Covers);
        Assert.Equal("r1", rows[1].Run);
    }

    [Fact]
    public void TheLatestRowOfEachTestWinsInTheGivenOrder()
    {
        IReadOnlyList<LedgerEntry> latest = LedgerRules.Latest(LedgerRules.Parse(Text), LedgerRules.IntegrityTests);
        Assert.Equal(["save.kill", "save.reset"], latest.Select(row => row.Test));
        Assert.True(latest[0].Passed);
        Assert.Equal("2026-12-03T10:00:00", latest[0].Time);
    }

    [Fact]
    public void AnEmptyLedgerHasNoRows()
    {
        Assert.Empty(LedgerRules.Latest(LedgerRules.Parse(string.Empty), LedgerRules.IntegrityTests));
    }

    [Fact]
    public void TheLatestRowsShowNewestFirst()
    {
        LedgerEntry Row(string test, string time) => new(time, test, true, [], null, null, null);
        IReadOnlyList<LedgerEntry> rows = [Row("save.kill", "2026-12-01T10:00:00"), Row("save.reset", "2026-12-05T10:00:00"), Row("save.restart.persist_progress", "2026-12-03T10:00:00")];
        Assert.Equal(["save.reset", "save.restart.persist_progress", "save.kill"], LedgerRules.Latest(rows, LedgerRules.IntegrityTests).Select(row => row.Test));
    }}
