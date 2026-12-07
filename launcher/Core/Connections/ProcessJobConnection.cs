// FILE: launcher/Core/Connections/ProcessJobConnection.cs
// WHAT: This process and the helper processes it starts: its own process id (written into the patch operation journal), and a Windows job object with "kill on job close" for a helper process the launcher starts (the art bridge, IlPatcher): when the launcher or eeh-core ends, even when it is killed, Windows ends that process and its children too, so no orphan keeps writing.
// ROLE: Connections
// TALKS TO: launcher/Core/Connections/DataFolderConnection.cs
// EDIT HERE: only for short-lived helpers. Never put the game (epic.exe) in such a job: the launcher must not end the game when it closes (BUILD_PROMPT 6.7).

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace EEH.Core.Connections;

public static class ProcessJobConnection
{
    private const int ExtendedLimitInformationClass = 9;
    private const uint KillOnJobClose = 0x2000;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The id of the running eeh-core or launcher process (shown in the journal, never used to stop anything).
    public static int CurrentProcessId => Environment.ProcessId;

    // Puts a started process in a new kill-on-close job; dispose the returned handle once the process has exited. Null (with one log line) when Windows
    // refuses or off Windows: the process then simply runs without the tie.
    public static SafeFileHandle? TieToLauncher(Process process)
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }
        SafeFileHandle job = CreateJobObject(IntPtr.Zero, null);
        var limits = new ExtendedLimits { Basic = new BasicLimits { LimitFlags = KillOnJobClose } };
        bool tied = !job.IsInvalid
            && SetInformationJobObject(job, ExtendedLimitInformationClass, ref limits, (uint)Marshal.SizeOf<ExtendedLimits>())
            && AssignProcessToJobObject(job, process.SafeHandle);
        if (tied)
        {
            return job;
        }
        DataFolderConnection.AppendLogLine($"ProcessJobConnection.TieToLauncher: process {process.Id} runs without a job: {new Win32Exception(Marshal.GetLastWin32Error()).Message}");
        job.Dispose();
        return null;
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateJobObjectW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateJobObject(IntPtr security, string? name);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(SafeFileHandle job, int informationClass, ref ExtendedLimits information, uint length);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(SafeFileHandle job, SafeProcessHandle process);

    // JOBOBJECT_BASIC_LIMIT_INFORMATION, JOBOBJECT_EXTENDED_LIMIT_INFORMATION and IO_COUNTERS as Windows lays them out; only LimitFlags is set.
    [StructLayout(LayoutKind.Sequential)]
    private struct BasicLimits
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize;
        public UIntPtr MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct InputOutputCounters
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ExtendedLimits
    {
        public BasicLimits Basic;
        public InputOutputCounters Counters;
        public UIntPtr ProcessMemoryLimit;
        public UIntPtr JobMemoryLimit;
        public UIntPtr PeakProcessMemoryUsed;
        public UIntPtr PeakJobMemoryUsed;
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: TieToLauncher is called by launcher/Core/Connections/UnityPyConnection.cs and IlPatcherConnection.cs right after they start their process; CurrentProcessId by launcher/Core/Actions/PatchWriteActions.cs and launcher/Core/Actions/SaveWriteActions.cs; SaveRegistryConnection.cs ties reg.exe the same way)
}
