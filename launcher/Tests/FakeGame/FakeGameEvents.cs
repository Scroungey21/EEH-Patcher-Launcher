// FILE: launcher/Tests/FakeGame/FakeGameEvents.cs
// WHAT: What the fake test game reports and does while it runs (Phase 4): one JSON line per event into fake_game_events.jsonl next to the program (started, dialog-shown, play-clicked, game-window-shown, close-received, close-ignored, quit-requested, save-touched, exiting with its exit code and why), the one-shot timers (backstop, quit, crash), ending the process at once, and touching the scratch save when asked. Its own file so the program and the windows both call it and never each other.
// ROLE: Tests
// TALKS TO: launcher/Tests/FakeGame/FakeGameControl.cs
// EDIT HERE: the events file name and the scratch root are the constants in SETUP. Never copy the fake game into the real game folder.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json;

namespace EEH.Tests.FakeGame;

public static class FakeGameEvents
{
    public const string EventsFileName = "fake_game_events.jsonl";
    private const string ScratchRoot = @"HKCU\Software\EEHRestorationTest\";
    private const string SessionValueName = "FakeGameSession";
    private const string DatabaseName = "eeh_local.db";
    private static readonly Lock Writing = new();
    private static readonly List<Timer> Timers = [];

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // One event line: {"event": name, "time": UTC ISO time, "processId": n, ...details}.
    public static void Report(string name, IReadOnlyDictionary<string, object?>? details = null)
    {
        var line = new Dictionary<string, object?> { ["event"] = name, ["time"] = DateTimeOffset.UtcNow.ToString("O"), ["processId"] = Environment.ProcessId };
        foreach (var pair in details ?? new Dictionary<string, object?>())
        {
            line[pair.Key] = pair.Value;
        }
        lock (Writing)
        {
            File.AppendAllText(Path.Combine(AppContext.BaseDirectory, EventsFileName), JsonSerializer.Serialize(line) + "\n");
        }
    }

    // Ends the process at once with the code (a crash or the backstop: no window is closed, nothing else runs).
    public static void EndNow(int exitCode, string why)
    {
        Report("exiting", new Dictionary<string, object?> { ["exitCode"] = exitCode, ["why"] = why });
        Environment.Exit(exitCode);
    }

    // Arms a one-shot timer that keeps running until the process ends.
    public static void After(double seconds, Action action)
    {
        Timers.Add(new Timer(_ => action(), null, TimeSpan.FromSeconds(seconds), Timeout.InfiniteTimeSpan));
    }

    // The scratch save the control names, touched like the real game writes its save; a key outside the scratch root is refused.
    public static void TouchSave(FakeGameControl control)
    {
        if (control.TouchSaveKey is { } key)
        {
            bool scratch = key.StartsWith(ScratchRoot, StringComparison.OrdinalIgnoreCase);
            if (scratch && OperatingSystem.IsWindows())
            {
                using var opened = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(key["HKCU\\".Length..]);
                opened.SetValue(SessionValueName, DateTimeOffset.UtcNow.ToString("O"));
            }
            Report(scratch ? "save-touched" : "save-touch-refused", new Dictionary<string, object?> { ["key"] = key });
        }
        if (control.TouchSaveFolder is { } folder)
        {
            Directory.CreateDirectory(folder);
            File.AppendAllText(Path.Combine(folder, DatabaseName), $"fake game session {DateTimeOffset.UtcNow:O}\n");
            Report("save-touched", new Dictionary<string, object?> { ["folder"] = folder });
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: launcher/Tests/FakeGame/FakeGameProgram.cs and launcher/Tests/FakeGame/FakeGameWindows.cs call these)
}
