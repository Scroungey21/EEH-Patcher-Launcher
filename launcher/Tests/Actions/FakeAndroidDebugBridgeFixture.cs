// FILE: launcher/Tests/Actions/FakeAndroidDebugBridgeFixture.cs
// WHAT: A scratch folder holding the fake adb (launcher/Tests/FakeAndroidDebugBridge, built by the same configuration) as adb.exe, its fake_adb.json written, its fake_adb_events.jsonl read; on Dispose every fake that logged "started" and still runs from this folder is stopped by its own handle, then the folder is removed. Never the real adb: tests always pass Program as the explicit adb path.
// ROLE: Tests
// TALKS TO: nothing

using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace EEH.Tests;

public sealed class FakeAndroidDebugBridgeFixture : IDisposable
{
    public const string ControlFileName = "fake_adb.json";
    public const string EventsFileName = "fake_adb_events.jsonl";
    public const string Serial = "FAKE0001";
    public const string ObbFolder = "/sdcard/Android/obb/com.gamevil.elements/";
    private static readonly string[] ProgramFiles = ["eeh-fake-adb.exe", "eeh-fake-adb.dll", "eeh-fake-adb.deps.json", "eeh-fake-adb.runtimeconfig.json"];

    public FakeAndroidDebugBridgeFixture(object? control = null)
    {
        Folder = Path.Combine(Path.GetTempPath(), $"eeh-fake-adb-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Folder);
        string build = BuildFolder();
        foreach (string name in ProgramFiles)
        {
            File.Copy(Path.Combine(build, name), Path.Combine(Folder, name));
        }
        File.Copy(Path.Combine(build, "eeh-fake-adb.exe"), Program);
        WriteControl(control ?? new { });
    }

    public string Folder { get; }

    public string Program => Path.Combine(Folder, "adb.exe");

    // launcher/Tests/FakeAndroidDebugBridge/bin/<configuration>/net10.0, found from the test binaries (launcher/Tests/bin/<configuration>/net10.0).
    public static string BuildFolder()
    {
        var tests = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
        string configuration = tests.Parent!.Name;
        string folder = Path.Combine(tests.Parent!.Parent!.Parent!.FullName, "FakeAndroidDebugBridge", "bin", configuration, "net10.0");
        if (!File.Exists(Path.Combine(folder, "eeh-fake-adb.exe")))
        {
            throw new InvalidOperationException($"The fake adb is not built in {folder}; build launcher/Launcher.slnx first.");
        }
        return folder;
    }

    public void WriteControl(object control) => File.WriteAllText(Path.Combine(Folder, ControlFileName), JsonSerializer.Serialize(control));

    // One ready phone with the game: the APKs as remote paths under /data/app/, the OBBs in the game's OBB folder, each standing for a local scratch file.
    public static object Phone(IReadOnlyDictionary<string, string> apks, IReadOnlyDictionary<string, string> obbs, int pullDelayMilliseconds = 0, string? hangOn = null)
    {
        var files = new Dictionary<string, string>();
        var remoteApks = new List<string>();
        foreach (var pair in apks)
        {
            string remote = "/data/app/~~fake==/com.gamevil.elements-1==/" + pair.Key;
            remoteApks.Add(remote);
            files[remote] = pair.Value;
        }
        foreach (var pair in obbs)
        {
            files[ObbFolder + pair.Key] = pair.Value;
        }
        return new
        {
            devices = new[] { Serial + "            device usb:1-1 product:panther model:Pixel_7 device:panther transport_id:1" },
            packages = new Dictionary<string, string[]> { [Serial] = [.. remoteApks] },
            files,
            pullDelayMilliseconds,
            hangOn,
        };
    }

    // Every event line so far (a half-written line is skipped).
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

    // The argument lists of every run, joined with spaces.
    public IReadOnlyList<string> Commands()
    {
        return Events().Where(item => item.GetProperty("event").GetString() == "started")
            .Select(item => string.Join(' ', item.GetProperty("arguments").EnumerateArray().Select(argument => argument.GetString()))).ToList();
    }

    public bool AnyRefused() => Events().Any(item => item.GetProperty("event").GetString() == "refused");

    public void Dispose()
    {
        foreach (int processId in Events().Where(item => item.GetProperty("event").GetString() == "started").Select(item => item.GetProperty("processId").GetInt32()).Distinct())
        {
            StopIfOurs(processId);
        }
        try
        {
            Directory.Delete(Folder, recursive: true);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
        }
    }

    // Stops a fake seen in the events only when it still runs and its program is this folder's adb.exe (never another process with that id).
    private void StopIfOurs(int processId)
    {
        try
        {
            using Process process = Process.GetProcessById(processId);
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
}
