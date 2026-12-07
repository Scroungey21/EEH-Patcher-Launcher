// FILE: launcher/Core/Shapes/LedgerEntry.cs
// WHAT: One row of the evidence ledger restoration/data/results.jsonl (BUILD_PROMPT 7.5, format of restoration/tools/eeh/ledger.py record): time, test, passed, covers, run, platform, notes. Read for the Saves screen's Save integrity rows.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Time is kept as the ledger writes it (local "yyyy-MM-ddTHH:mm:ss", no zone). Unknown keys are allowed (the ledger is the harness's file, and may grow).
public sealed record LedgerEntry(
    [property: JsonPropertyName("time"), JsonPropertyOrder(1)] string Time,
    [property: JsonPropertyName("test"), JsonPropertyOrder(2)] string Test,
    [property: JsonPropertyName("passed"), JsonPropertyOrder(3)] bool Passed,
    [property: JsonPropertyName("covers"), JsonPropertyOrder(4)] IReadOnlyList<string> Covers,
    [property: JsonPropertyName("run"), JsonPropertyOrder(5)] string? Run,
    [property: JsonPropertyName("platform"), JsonPropertyOrder(6)] string? Platform,
    [property: JsonPropertyName("notes"), JsonPropertyOrder(7)] string? Notes)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
