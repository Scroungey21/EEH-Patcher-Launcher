// FILE: launcher/Tests/FakeAndroidDebugBridge/FakeAndroidDebugBridgeEvents.cs
// WHAT: What the fake adb reports: one JSON line per run into fake_adb_events.jsonl next to the program (the arguments, the process id, then the exit code or "refused"), so tests can prove which commands the launcher sent and that nothing that writes to a phone was ever asked for.
// ROLE: Tests
// TALKS TO: nothing
// EDIT HERE: the events file name is the constant in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json;

namespace EEH.Tests.FakeAndroidDebugBridge;

public static class FakeAndroidDebugBridgeEvents
{
    public const string EventsFileName = "fake_adb_events.jsonl";
    private const int Attempts = 20;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // One event line: {"event": name, "time": UTC ISO time, "processId": n, "arguments": [...], ...details}. Several fakes may run at once, so a
    // locked file is retried.
    public static void Report(string name, string[] arguments, IReadOnlyDictionary<string, object?>? details = null)
    {
        var line = new Dictionary<string, object?> { ["event"] = name, ["time"] = DateTimeOffset.UtcNow.ToString("O"), ["processId"] = Environment.ProcessId, ["arguments"] = arguments };
        foreach (var pair in details ?? new Dictionary<string, object?>())
        {
            line[pair.Key] = pair.Value;
        }
        string text = JsonSerializer.Serialize(line) + "\n";
        for (int attempt = 0; attempt < Attempts; attempt++)
        {
            try
            {
                File.AppendAllText(Path.Combine(AppContext.BaseDirectory, EventsFileName), text);
                return;
            }
            catch (IOException)
            {
                Thread.Sleep(25);
            }
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: launcher/Tests/FakeAndroidDebugBridge/FakeAndroidDebugBridgeProgram.cs calls it)
}
