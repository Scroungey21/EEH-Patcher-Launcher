// FILE: launcher/Tests/FakeAndroidDebugBridge/FakeAndroidDebugBridgeProgram.cs
// WHAT: Entry point of the fake adb (Phase 9a): reads fake_adb.json next to the program, reports the run, and answers the read-only commands the launcher sends (version, devices -l, -s SERIAL shell pm path, shell stat -c %s 'PATH', shell ls -1 FOLDER, pull REMOTE LOCAL) from that file and the scratch files it names. Every other command (install, uninstall, push, rm, root, kill-server, ...) is refused with exit 1 and reported "refused", so a test sees it.
// ROLE: Tests
// TALKS TO: launcher/Tests/FakeAndroidDebugBridge/FakeAndroidDebugBridgeControl.cs, launcher/Tests/FakeAndroidDebugBridge/FakeAndroidDebugBridgeListing.cs, launcher/Tests/FakeAndroidDebugBridge/FakeAndroidDebugBridgeEvents.cs
// EDIT HERE: the control file name, the hang length and the block size are the constants in SETUP. Never put this program where the real adb is looked for.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json;

namespace EEH.Tests.FakeAndroidDebugBridge;

public static class FakeAndroidDebugBridgeProgram
{
    public const string ControlFileName = "fake_adb.json";
    private const int BlockBytes = 64 * 1024;
    private static readonly TimeSpan HangLength = TimeSpan.FromSeconds(60);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    private static FakeAndroidDebugBridgeControl ReadControl()
    {
        string path = Path.Combine(AppContext.BaseDirectory, ControlFileName);
        return File.Exists(path) ? JsonSerializer.Deserialize<FakeAndroidDebugBridgeControl>(File.ReadAllText(path)) ?? new FakeAndroidDebugBridgeControl() : new FakeAndroidDebugBridgeControl();
    }

    // The answer to one command line: its exit code (the text is written as it goes).
    private static int Answer(FakeAndroidDebugBridgeControl control, string? serial, string[] rest)
    {
        return rest switch
        {
            ["version"] => Version(control),
            ["devices", "-l"] => Devices(control),
            ["shell", "pm", "path", string package] when serial is not null => Packages(control, serial, package),
            ["shell", "stat", "-c", "%s", string quoted] when serial is not null => Size(control, quoted.Trim('\'')),
            ["shell", "ls", "-1", string folder] when serial is not null => Listing(control, serial, folder),
            ["pull", string remote, string local] when serial is not null => Pull(control, remote, local),
            _ => -1,
        };
    }

    private static int Version(FakeAndroidDebugBridgeControl control)
    {
        Console.Out.Write((control.Version ?? "fake: not adb") + "\nVersion 35.0.2-fake\n");
        return 0;
    }

    private static int Devices(FakeAndroidDebugBridgeControl control)
    {
        Console.Out.Write("List of devices attached\n" + string.Concat((control.Devices ?? []).Select(line => line + "\n")) + "\n");
        return 0;
    }

    private static int Packages(FakeAndroidDebugBridgeControl control, string serial, string package)
    {
        IReadOnlyList<string> paths = control.Packages is { } all && all.TryGetValue(serial, out var listed) ? listed : [];
        Console.Out.Write(string.Concat(paths.Select(path => "package:" + path + "\n")));
        return package.Length > 0 && paths.Count > 0 ? 0 : 1;
    }

    private static int Size(FakeAndroidDebugBridgeControl control, string remote)
    {
        if (control.Sizes is { } sizes && sizes.TryGetValue(remote, out long size))
        {
            Console.Out.Write(size + "\n");
            return 0;
        }
        if (control.Files is { } files && files.TryGetValue(remote, out string? local) && File.Exists(local))
        {
            Console.Out.Write(new FileInfo(local).Length + "\n");
            return 0;
        }
        Console.Error.Write("stat: '" + remote + "': No such file or directory\n");
        return 1;
    }

    private static int Listing(FakeAndroidDebugBridgeControl control, string serial, string folder)
    {
        if (control.Listings is { } listings && listings.TryGetValue(serial, out FakeAndroidDebugBridgeListing? listing))
        {
            Console.Out.Write(listing.Output);
            Console.Error.Write(listing.Error);
            return listing.ExitCode;
        }
        IEnumerable<string> names = (control.Files ?? new Dictionary<string, string>()).Keys
            .Where(remote => remote.StartsWith(folder, StringComparison.Ordinal) && !remote[folder.Length..].Contains('/'))
            .Select(remote => remote[folder.Length..]);
        Console.Out.Write(string.Concat(names.Select(name => name + "\n")));
        return 0;
    }

    // The scratch file copied to local in 64 KiB blocks with the delay between them, so the launcher's polled progress sees it grow.
    private static int Pull(FakeAndroidDebugBridgeControl control, string remote, string local)
    {
        if (control.Files is not { } files || !files.TryGetValue(remote, out string? source) || !File.Exists(source))
        {
            Console.Error.Write("adb: error: failed to stat remote object '" + remote + "': No such file or directory\n");
            return 1;
        }
        using (FileStream from = File.OpenRead(source))
        using (FileStream to = new(local, FileMode.Create, FileAccess.Write, FileShare.Read))
        {
            var block = new byte[BlockBytes];
            for (int read = from.Read(block); read > 0; read = from.Read(block))
            {
                to.Write(block, 0, read);
                to.Flush();
                Thread.Sleep(control.PullDelayMilliseconds);
            }
        }
        Console.Out.Write(remote + ": 1 file pulled, 0 skipped.\n");
        return 0;
    }

    // ===== 3. RUN: what executes when this file is used =====
    public static int Main(string[] arguments)
    {
        FakeAndroidDebugBridgeControl control = ReadControl();
        FakeAndroidDebugBridgeEvents.Report("started", arguments);
        (string? serial, string[] rest) = arguments is ["-s", string chosen, .. var after] ? (chosen, after) : (null, arguments);
        string word = rest is ["shell", string inner, ..] ? inner : rest.FirstOrDefault() ?? string.Empty;
        if (word == control.HangOn)
        {
            Thread.Sleep(HangLength);
            return 99;
        }
        if (word == control.FailOn)
        {
            Console.Error.Write("error: fake failure\n");
            FakeAndroidDebugBridgeEvents.Report("exiting", arguments, new Dictionary<string, object?> { ["exitCode"] = 1 });
            return 1;
        }
        int exitCode = Answer(control, serial, rest);
        FakeAndroidDebugBridgeEvents.Report(exitCode < 0 ? "refused" : "exiting", arguments, new Dictionary<string, object?> { ["exitCode"] = exitCode < 0 ? 1 : exitCode });
        return exitCode < 0 ? 1 : exitCode;
    }
}
