// FILE: launcher/Tests/Actions/FakeGameFixture.cs
// WHAT: A scratch fake install for Phase 4 tests: the GameFolderFixture layout (epic_Data, mainData, Managed DLLs) with the fake test game (launcher/Tests/FakeGame, built by the same configuration) copied in as epic.exe, its fake_game.json written, its fake_game_events.jsonl read and waited on, its game window closed with WM_CLOSE, a fake started directly when a test needs a running epic.exe; on Dispose every fake process it saw is stopped by its own handle (only one whose program lies in this folder) and waited for, then the folder is removed. Never the real game: tests that use it sit in the one-at-a-time saves collection.
// ROLE: Tests
// TALKS TO: launcher/Tests/Actions/GameFolderFixture.cs

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace EEH.Tests;

public sealed class FakeGameFixture : IDisposable
{
    public const string ControlFileName = "fake_game.json";
    public const string EventsFileName = "fake_game_events.jsonl";
    public const string GameWindowTitle = "EEH Fake Game";
    private const uint CloseMessage = 0x0010;
    private static readonly string[] ProgramFiles = ["eeh-fake-game.exe", "eeh-fake-game.dll", "eeh-fake-game.deps.json", "eeh-fake-game.runtimeconfig.json"];
    private readonly GameFolderFixture install;
    private readonly List<Process> started = [];

    // control: the fake_game.json keys (dialog, exitCode, exitAfterSeconds, crashAfterSeconds, ignoreClose, maximumSeconds, touchSaveKey, ...);
    // maximumSeconds defaults to 60 here so a forgotten fake ends on its own.
    public FakeGameFixture(IReadOnlyDictionary<string, object?>? control = null, bool withRestoration = false)
    {
        install = new GameFolderFixture(withRestoration);
        string build = BuildFolder();
        foreach (string name in ProgramFiles)
        {
            File.Copy(Path.Combine(build, name), Path.Combine(Folder, name), overwrite: true);
        }
        File.Copy(Path.Combine(build, "eeh-fake-game.exe"), Path.Combine(Folder, "epic.exe"), overwrite: true);
        WriteControl(control ?? new Dictionary<string, object?>());
    }

    public string Folder => install.Folder;

    public string Program => Path.Combine(Folder, "epic.exe");

    public GameFolderFixture Install => install;

    // launcher/Tests/FakeGame/bin/<configuration>/net10.0, found from the test binaries (launcher/Tests/bin/<configuration>/net10.0).
    public static string BuildFolder()
    {
        var tests = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
        string configuration = tests.Parent!.Name;
        string folder = Path.Combine(tests.Parent!.Parent!.Parent!.FullName, "FakeGame", "bin", configuration, "net10.0");
        if (!File.Exists(Path.Combine(folder, "eeh-fake-game.exe")))
        {
            throw new InvalidOperationException($"The fake test game is not built in {folder}; build launcher/Launcher.slnx first.");
        }
        return folder;
    }

    public void WriteControl(IReadOnlyDictionary<string, object?> control)
    {
        var values = new Dictionary<string, object?>(control);
        values.TryAdd("maximumSeconds", 60);
        File.WriteAllText(Path.Combine(Folder, ControlFileName), JsonSerializer.Serialize(values));
    }

    // Every event line so far (the file may be mid-write: a half line is skipped).
    public IReadOnlyList<JsonElement> Events()
    {
        string path = Path.Combine(Folder, EventsFileName);
        if (!File.Exists(path))
        {
            return [];
        }
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var events = new List<JsonElement>();
        foreach (string line in reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                events.Add(JsonDocument.Parse(line).RootElement.Clone());
            }
            catch (JsonException)
            {
            }
        }
        return events;
    }

    public IReadOnlyList<string> EventNames() => Events().Select(item => item.GetProperty("event").GetString()!).ToList();

    // The first event of that name, waited for up to timeout; null when it did not come.
    public JsonElement? WaitForEvent(string name, TimeSpan timeout)
    {
        var watch = Stopwatch.StartNew();
        do
        {
            foreach (JsonElement item in Events().Where(item => item.GetProperty("event").GetString() == name))
            {
                return item;
            }
            Thread.Sleep(100);
        }
        while (watch.Elapsed < timeout);
        return null;
    }

    // Starts the fake directly (not through Play), held by this fixture and stopped on Dispose.
    public Process StartDirect(string arguments = "")
    {
        Process process = System.Diagnostics.Process.Start(new ProcessStartInfo(Program, arguments) { UseShellExecute = true, WorkingDirectory = Folder })!;
        started.Add(process);
        return process;
    }

    // Posts WM_CLOSE to the "EEH Fake Game" window of processId (the in-game quit of the fake); false when that window is not found.
    public static bool PostClose(int processId)
    {
        IntPtr found = IntPtr.Zero;
        WindowVisitor visit = (window, _) =>
        {
            GetWindowThreadProcessId(window, out int owner);
            var text = new StringBuilder(256);
            GetWindowTextW(window, text, text.Capacity);
            bool match = owner == processId && text.ToString() == GameWindowTitle;
            found = match ? window : found;
            return !match;
        };
        EnumWindows(visit, IntPtr.Zero);
        GC.KeepAlive(visit);
        return found != IntPtr.Zero && PostMessageW(found, CloseMessage, IntPtr.Zero, IntPtr.Zero);
    }

    // The process ids of every fake that logged "started" in this folder.
    public IReadOnlyList<int> StartedProcessIds()
    {
        return Events().Where(item => item.GetProperty("event").GetString() == "started").Select(item => item.GetProperty("processId").GetInt32()).Distinct().ToList();
    }

    public void Dispose()
    {
        foreach (Process process in started)
        {
            StopHeld(process);
        }
        foreach (int processId in StartedProcessIds())
        {
            StopIfOurs(processId);
        }
        Thread.Sleep(200);
        try
        {
            install.Dispose();
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static void StopHeld(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill();
            }
            process.WaitForExit(10000);
        }
        catch (Exception problem) when (problem is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
        }
        process.Dispose();
    }

    // Stops a fake seen in the events only when it still runs and its program is this folder's epic.exe (never another process with that id).
    private void StopIfOurs(int processId)
    {
        try
        {
            using Process process = System.Diagnostics.Process.GetProcessById(processId);
            string? image = process.MainModule?.FileName;
            if (image is not null && string.Equals(Path.GetFullPath(image), Path.GetFullPath(Program), StringComparison.OrdinalIgnoreCase) && !process.HasExited)
            {
                process.Kill();
                process.WaitForExit(10000);
            }
        }
        catch (Exception problem) when (problem is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
        }
    }

    private delegate bool WindowVisitor(IntPtr window, IntPtr parameter);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(WindowVisitor visitor, IntPtr parameter);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out int processId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextW(IntPtr window, StringBuilder text, int capacity);

    [DllImport("user32.dll")]
    private static extern bool PostMessageW(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
}
