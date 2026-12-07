// FILE: launcher/Core/Connections/GameSessionConnection.cs
// WHAT: The game session's process (BUILD_PROMPT 5.1, 6.7): starts <install>\epic.exe with the launch arguments in the install folder through the shell (no handle inheritance, never in the job object, so closing the launcher never closes the game), holds its process handle, waits for it, and ends only that process through that handle when a Force quit was confirmed. It never looks a process up by name and never stops anything else.
// ROLE: Connections
// TALKS TO: launcher/Core/Connections/DataFolderConnection.cs
// EDIT HERE: the wait after a kill and the polling step are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace EEH.Core.Connections;

public sealed class GameSessionConnection : IDisposable
{
    private const string ExecutableName = "epic.exe";
    private const int PollMilliseconds = 200;
    private static readonly TimeSpan ExitAfterKill = TimeSpan.FromSeconds(10);
    private readonly Process process;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    private GameSessionConnection(Process process, DateTimeOffset startedUtc)
    {
        this.process = process;
        ProcessId = process.Id;
        StartedUtc = startedUtc;
    }

    // The process id the launcher started (shown and recorded; the handle, not this number, is what Kill uses).
    public int ProcessId { get; }

    public DateTimeOffset StartedUtc { get; }

    // True only when Kill ended a process that was still running.
    public bool ForceQuitDone { get; private set; }

    public bool HasExited => process.HasExited;

    // Starts <installFolder>\epic.exe (UseShellExecute: no inherited handles, no error dialog) with argumentText, working folder the install. Null and the
    // problem when it cannot start; one log line either way.
    public static GameSessionConnection? Start(string installFolder, string argumentText, DateTimeOffset now, out string? problem)
    {
        string program = Path.Combine(installFolder, ExecutableName);
        var start = new ProcessStartInfo(program) { UseShellExecute = true, WorkingDirectory = installFolder, Arguments = argumentText, ErrorDialog = false };
        try
        {
            Process? started = Process.Start(start);
            problem = started is null ? "Windows started no process" : null;
            GameSessionConnection? session = started is null ? null : new GameSessionConnection(started, StartTimeOf(started, now));
            DataFolderConnection.AppendLogLine($"GameSessionConnection.Start: {program} {argumentText}: {(session is null ? problem : $"process {session.ProcessId}")}");
            return session;
        }
        catch (Exception failure) when (failure is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            problem = failure.Message.TrimEnd('.');
            DataFolderConnection.AppendLogLine($"GameSessionConnection.Start: {program} {argumentText}: {problem}");
            return null;
        }
    }

    private static DateTimeOffset StartTimeOf(Process process, DateTimeOffset fallback)
    {
        try
        {
            return new DateTimeOffset(process.StartTime.ToUniversalTime(), TimeSpan.Zero);
        }
        catch (Exception failure) when (failure is InvalidOperationException or Win32Exception or NotSupportedException)
        {
            return fallback;
        }
    }

    // Waits up to timeout for the game to end, returning early when stop is cancelled; true when it has ended.
    public bool WaitFor(TimeSpan timeout, CancellationToken stop)
    {
        var watch = Stopwatch.StartNew();
        while (!process.WaitForExit(PollMilliseconds))
        {
            if (stop.IsCancellationRequested || watch.Elapsed >= timeout)
            {
                return false;
            }
        }
        return true;
    }

    // Waits for the game to end. When forceQuit is cancelled, the held process is killed once and the wait goes on for up to ten seconds. Returns the
    // exit code, or null when the process did not end after the kill.
    public int? WaitForExit(CancellationToken forceQuit)
    {
        while (!process.WaitForExit(PollMilliseconds))
        {
            if (forceQuit.IsCancellationRequested)
            {
                Kill();
                bool ended = process.WaitForExit(ExitAfterKill);
                DataFolderConnection.AppendLogLine($"GameSessionConnection.WaitForExit: process {ProcessId} {(ended ? "ended after the kill" : "did not end within 10 s of the kill")}");
                return ended ? ExitCodeOf() : null;
            }
        }
        return ExitCodeOf();
    }

    private int? ExitCodeOf()
    {
        process.WaitForExit();
        int code = process.ExitCode;
        DataFolderConnection.AppendLogLine($"GameSessionConnection: process {ProcessId} exited with {code}{(ForceQuitDone ? " (force quit)" : "")}");
        return code;
    }

    // Ends the held process (only that one, never its children, never by name); false when it had already ended or Windows refused.
    public bool Kill()
    {
        try
        {
            if (process.HasExited)
            {
                return false;
            }
            process.Kill(entireProcessTree: false);
            ForceQuitDone = true;
            DataFolderConnection.AppendLogLine($"GameSessionConnection.Kill: process {ProcessId} killed through its own handle");
            return true;
        }
        catch (Exception failure) when (failure is Win32Exception or InvalidOperationException or NotSupportedException)
        {
            DataFolderConnection.AppendLogLine($"GameSessionConnection.Kill: process {ProcessId} could not be killed: {failure.Message}");
            return false;
        }
    }

    // Releases the handle only; the game keeps running.
    public void Dispose()
    {
        process.Dispose();
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/PlayActions.cs)
}
