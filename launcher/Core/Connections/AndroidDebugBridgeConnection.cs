// FILE: launcher/Core/Connections/AndroidDebugBridgeConnection.cs
// WHAT: adb.exe, the one outside program of the phone source (BUILD_PROMPT 5.1 source 5, 5.6): the candidate adb.exe files in the search order (the given one alone; else the PATH folders, then the settings path), and one run of adb with an argument list, no window, dedicated output readers, a timeout and a cancel, and a pull's progress by polling the local file's size. adb runs outside the launcher's job object; on a timeout or a cancel only this client is killed, by its own handle; kill-server is never run.
// ROLE: Connections
// TALKS TO: launcher/Core/Shapes/AndroidDebugBridgeRun.cs, launcher/Core/Shapes/SdkToolOrigin.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/AndroidSourceConnection.cs, launcher/Core/Connections/FileSystemConnection.cs
// EDIT HERE: the poll interval and the output grace are the constants in SETUP. Which commands run, and what their text means, is launcher/Core/Rules/AndroidDebugBridgeRules.cs.
//            Never tie adb to launcher/Core/Connections/ProcessJobConnection.cs: a client inside a kill-on-close job puts the adb server it starts into that job, and the server (shared with scrcpy) would die with eeh-core.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using EEH.Core.Shapes;

namespace EEH.Core.Connections;

public static class AndroidDebugBridgeConnection
{
    private const string PathVariable = "PATH";
    private const int PollMilliseconds = 100;
    private const int KillWaitMilliseconds = 2000;
    // How long to wait, after the client exits, for its output readers to reach the end. The wait ends at once when they do; the full grace is
    // only spent when another process retains the pipes. Dedicated readers avoid thread-pool callback starvation on a busy PC.
    private static readonly TimeSpan OutputGrace = TimeSpan.FromSeconds(5);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The existing files named programName to try, in order: a given argument is the only candidate (a missing file gives none, never a fall back);
    // otherwise every PATH folder (pathValue, or the process's PATH when null), then the settings path. Whether one answers is the caller's check.
    public static IReadOnlyList<(string Path, SdkToolOrigin Origin)> Candidates(string? argument, string? settingsPath, string programName, string? pathValue = null)
    {
        if (argument is not null)
        {
            string? given = AndroidSourceConnection.FullPathOf(argument);
            return given is not null && File.Exists(given) ? [(given, SdkToolOrigin.Argument)] : [];
        }
        var found = new List<(string, SdkToolOrigin)>();
        foreach (string folder in (pathValue ?? Environment.GetEnvironmentVariable(PathVariable) ?? string.Empty).Split(';'))
        {
            string? file = folder.Trim().Trim('"') is { Length: > 0 } trimmed ? AndroidSourceConnection.FullPathOf(Path.Combine(trimmed, programName)) : null;
            if (file is not null && File.Exists(file) && !found.Any(item => string.Equals(item.Item1, file, StringComparison.OrdinalIgnoreCase)))
            {
                found.Add((file, SdkToolOrigin.Path));
            }
        }
        string? chosen = settingsPath is null ? null : AndroidSourceConnection.FullPathOf(settingsPath);
        if (chosen is not null && File.Exists(chosen) && !found.Any(item => string.Equals(item.Item1, chosen, StringComparison.OrdinalIgnoreCase)))
        {
            found.Add((chosen, SdkToolOrigin.Settings));
        }
        return found;
    }

    // One adb run: arguments passed one by one (never one shell string), no window, both outputs collected, waited for with WaitForExit(slice) only;
    // tick runs every poll while it waits (a pull's size poll). A timeout or a cancel kills this client alone.
    public static AndroidDebugBridgeRun Run(string program, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellation, Action? tick = null)
    {
        using var process = new Process { StartInfo = StartInfo(program, arguments) };
        var output = new StringBuilder();
        var error = new StringBuilder();
        if (!TryStart(process, program, arguments))
        {
            return new AndroidDebugBridgeRun(-1, string.Empty, string.Empty, Started: false);
        }
        StreamReader standardOutput = process.StandardOutput;
        StreamReader standardError = process.StandardError;
        Thread outputReader = StartReader(standardOutput, output);
        Thread errorReader = StartReader(standardError, error);
        (bool exited, bool timedOut) = Wait(process, timeout, cancellation, tick);
        FinishReader(outputReader, standardOutput);
        FinishReader(errorReader, standardError);
        var run = new AndroidDebugBridgeRun(exited ? process.ExitCode : -1, TextOf(output), TextOf(error), timedOut, !exited && !timedOut);
        DataFolderConnection.AppendLogLine($"AndroidDebugBridgeConnection.Run: {program} {string.Join(' ', arguments)}: {(exited ? $"exit {run.ExitCode}" : timedOut ? "timed out, client killed" : "cancelled, client killed")}");
        return run;
    }

    private static ProcessStartInfo StartInfo(string program, IReadOnlyList<string> arguments)
    {
        var start = new ProcessStartInfo(program)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }
        return start;
    }

    private static Thread StartReader(StreamReader reader, StringBuilder text)
    {
        var worker = new Thread(() => ReadOutput(reader, text)) { IsBackground = true };
        worker.Start();
        return worker;
    }

    private static void ReadOutput(StreamReader reader, StringBuilder text)
    {
        try
        {
            using (reader)
            {
                while (reader.ReadLine() is string line)
                {
                    lock (text) text.Append(line).Append('\n');
                }
            }
        }
        catch (Exception problem) when (problem is IOException or ObjectDisposedException or OperationCanceledException)
        {
            // The client ended or the local pipe was closed after the bounded grace.
        }
    }

    private static void FinishReader(Thread worker, StreamReader reader)
    {
        if (worker.Join(OutputGrace)) return;
        try
        {
            // A server may still hold the remote write handle. Close only our local read handle.
            reader.BaseStream.Dispose();
        }
        catch (Exception problem) when (problem is IOException or ObjectDisposedException or OperationCanceledException)
        {
            // The worker already completed and closed its stream.
        }
    }

    private static string TextOf(StringBuilder text)
    {
        lock (text)
        {
            return text.ToString();
        }
    }

    private static bool TryStart(Process process, string program, IReadOnlyList<string> arguments)
    {
        try
        {
            return process.Start();
        }
        catch (Exception problem) when (problem is Win32Exception or InvalidOperationException or IOException)
        {
            DataFolderConnection.AppendLogLine($"AndroidDebugBridgeConnection.Run: could not start {program} {string.Join(' ', arguments)}: {problem.Message}");
            return false;
        }
    }

    // (exited, timedOut); a client that is still running after the timeout or a cancel is killed by its own handle.
    private static (bool Exited, bool TimedOut) Wait(Process process, TimeSpan timeout, CancellationToken cancellation, Action? tick)
    {
        var watch = Stopwatch.StartNew();
        while (!process.WaitForExit(PollMilliseconds))
        {
            tick?.Invoke();
            bool timedOut = watch.Elapsed > timeout;
            if (timedOut || cancellation.IsCancellationRequested)
            {
                Kill(process);
                return (false, timedOut);
            }
        }
        tick?.Invoke();
        return (true, false);
    }

    private static void Kill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: false);
            process.WaitForExit(KillWaitMilliseconds);
        }
        catch (Exception problem) when (problem is InvalidOperationException or Win32Exception)
        {
            DataFolderConnection.AppendLogLine($"AndroidDebugBridgeConnection.Run: could not stop the adb client: {problem.Message}");
        }
    }

    // adb pull into local with its progress: copied gets the local file's size at every poll and at the end.
    public static AndroidDebugBridgeRun Pull(string program, IReadOnlyList<string> arguments, string local, TimeSpan timeout, Action<long>? copied, CancellationToken cancellation)
    {
        return Run(program, arguments, timeout, cancellation, copied is null ? null : () => copied(FileSystemConnection.SizeOf(local) ?? 0));
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/AndroidPhoneActions.cs, launcher/Core/Actions/AndroidActions.cs and launcher/Core/Actions/ToolsActions.cs)
}
