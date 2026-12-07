// FILE: launcher/Core/Connections/GameProcessConnection.cs
// WHAT: Whether the game runs from a given install (BUILD_PROMPT 6.4), or at all (Phase 3, for the per-user save): every process with the game's name is asked for its program path (QueryFullProcessImageNameW, which works for the 32-bit game from the 64-bit launcher), compared with <install>\epic.exe after links are resolved. Read only: it never stops, starts or changes a process.
// ROLE: Connections
// TALKS TO: launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/FileSystemConnection.cs
// EDIT HERE: the process name is a parameter only so a test can use a harmless renamed program; the real caller always passes the default "epic".

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace EEH.Core.Connections;

public static class GameProcessConnection
{
    public const string GameProcessName = "epic";
    private const uint QueryLimitedInformation = 0x1000;
    private const int PathCapacity = 32768;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // True when a process named processName runs <installFolder>\<processName>.exe; a process of that name whose path cannot be read counts as
    // running (refuse rather than guess). One log line per call.
    public static bool IsRunningFrom(string installFolder, string processName = GameProcessName)
    {
        string expected = FileSystemConnection.FinalPath(Path.Combine(installFolder, processName + ".exe"));
        Process[] processes = Process.GetProcessesByName(processName);
        try
        {
            bool running = processes.Any(process => IsSameProgram(ImagePath(process), expected));
            DataFolderConnection.AppendLogLine($"GameProcessConnection.IsRunningFrom: {processes.Length} {processName} process(es), {(running ? "one runs" : "none runs")} {expected}");
            return running;
        }
        finally
        {
            foreach (Process process in processes)
            {
                process.Dispose();
            }
        }
    }

    // Phase 3: true when any process named processName runs, from any folder (the save is per Windows user, so any game writes it). Read only; one
    // log line per call.
    public static bool IsAnyRunning(string processName = GameProcessName)
    {
        Process[] processes = Process.GetProcessesByName(processName);
        foreach (Process process in processes)
        {
            process.Dispose();
        }
        DataFolderConnection.AppendLogLine($"GameProcessConnection.IsAnyRunning: {processes.Length} {processName} process(es)");
        return processes.Length > 0;
    }

    // The matching decision: an unreadable path (null) counts as the game; otherwise the paths must be equal, links resolved, case ignored.
    public static bool IsSameProgram(string? imagePath, string expectedFinalPath)
    {
        return imagePath is null || string.Equals(FileSystemConnection.FinalPath(imagePath), expectedFinalPath, StringComparison.OrdinalIgnoreCase);
    }

    // The full program path of a process, or null when Windows does not say (no rights, or it has just ended).
    private static string? ImagePath(Process process)
    {
        try
        {
            using SafeProcessHandle handle = OpenProcess(QueryLimitedInformation, false, process.Id);
            if (handle.IsInvalid)
            {
                return null;
            }
            var buffer = new StringBuilder(PathCapacity);
            int length = buffer.Capacity;
            return QueryFullProcessImageName(handle, 0, buffer, ref length) ? buffer.ToString(0, length) : null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int processId);

    [DllImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageName(SafeProcessHandle process, uint flags, StringBuilder name, ref int size);

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/PatchWriteActions.cs and launcher/Core/Actions/SaveWriteActions.cs)
}
