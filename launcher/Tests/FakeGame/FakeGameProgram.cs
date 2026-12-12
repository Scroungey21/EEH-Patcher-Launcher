// FILE: launcher/Tests/FakeGame/FakeGameProgram.cs
// WHAT: Entry point of the fake test game (Phase 4): reads fake_game.json next to the program, reports "started" with its arguments, process id and the text of eeh_flags.json next to it (Phase 5: null when there is none), so a test sees the switch file the game would read, arms the backstop timer, runs the windows and reports "exiting" with the exit code. The events, timers and the scratch save touch are in launcher/Tests/FakeGame/FakeGameEvents.cs.
// ROLE: Tests
// TALKS TO: launcher/Tests/FakeGame/FakeGameControl.cs, launcher/Tests/FakeGame/FakeGameEvents.cs, launcher/Tests/FakeGame/FakeGameWindows.cs
// EDIT HERE: the control file name and the backstop exit code are the constants in SETUP. Never copy this program into the real game folder.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json;

namespace EEH.Tests.FakeGame;

public static class FakeGameProgram
{
    public const string ControlFileName = "fake_game.json";
    public const int BackstopExitCode = 99;
    public const string FlagsFileName = "eeh_flags.json";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    private static FakeGameControl ReadControl()
    {
        string path = Path.Combine(AppContext.BaseDirectory, ControlFileName);
        return File.Exists(path) ? JsonSerializer.Deserialize<FakeGameControl>(File.ReadAllText(path)) ?? new FakeGameControl() : new FakeGameControl();
    }

    // ===== 3. RUN: what executes when this file is used =====
    [STAThread]
    public static int Main(string[] arguments)
    {
        FakeGameControl control = ReadControl();
        string flagsPath = Path.Combine(AppContext.BaseDirectory, FlagsFileName);
        string? flags = File.Exists(flagsPath) ? File.ReadAllText(flagsPath) : null;
        FakeGameEvents.Report("started", new Dictionary<string, object?>
        {
            ["arguments"] = arguments, ["workingDirectory"] = Environment.CurrentDirectory, ["control"] = control, ["flagsFile"] = flags,
        });
        FakeGameEvents.After(control.MaximumSeconds, () => FakeGameEvents.EndNow(BackstopExitCode, "maximum"));
        int exitCode = new FakeGameWindows(control).Run();
        FakeGameEvents.Report("exiting", new Dictionary<string, object?> { ["exitCode"] = exitCode, ["why"] = "closed" });
        return exitCode;
    }
}
