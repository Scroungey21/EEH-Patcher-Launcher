// FILE: launcher/Core/Connections/LauncherInstanceConnection.cs
// WHAT: The launcher's single instance (BUILD_PROMPT 9) and its own window's bring-to-front (5.9): the named mutex Local\EEHRestoration-<first 16 hex of SHA-256 of the data folder's full path> claims the instance, the named event Local\EEHRestoration-show-<same> lets a second start ask the first to show its window (a background thread waits on it), and ShowWindow / SetForegroundWindow bring the launcher's own window (the handle the app passes) to the front. It never touches another program's window.
// ROLE: Connections
// TALKS TO: launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/InstanceClaim.cs
// EDIT HERE: the object name prefixes and the Windows constants are in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace EEH.Core.Connections;

public static class LauncherInstanceConnection
{
    private const string MutexPrefix = @"Local\EEHRestoration-";
    private const string ShowEventPrefix = @"Local\EEHRestoration-show-";
    private const int SuffixLength = 16;
    private const int AnyProcess = -1;
    private const int RestoreCommand = 9;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The name suffix of one data folder: the first 16 hex of SHA-256 of its full path in upper case.
    public static string SuffixOf(string dataFolderRoot)
    {
        string text = Path.GetFullPath(dataFolderRoot).TrimEnd('\\').ToUpperInvariant();
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..SuffixLength];
    }

    // Claims the single instance for this data folder: the handle when this is the first launcher (showRequested runs on a background thread each time a
    // second start signals), null when another launcher of the same data folder already holds it. Ownership is not taken: the open handle is the claim.
    public static IDisposable? Claim(string dataFolderRoot, Action showRequested)
    {
        string suffix = SuffixOf(dataFolderRoot);
        var mutex = new Mutex(false, MutexPrefix + suffix, out bool created);
        if (!created)
        {
            mutex.Dispose();
            DataFolderConnection.AppendLogLine($"LauncherInstanceConnection.Claim: another launcher holds {MutexPrefix + suffix}");
            return null;
        }
        var show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventPrefix + suffix);
        var claim = new InstanceClaim(mutex, show, showRequested);
        claim.Listen();
        DataFolderConnection.AppendLogLine($"LauncherInstanceConnection.Claim: holding {MutexPrefix + suffix}");
        return claim;
    }

    // A second start: lets the first launcher take the foreground and sets its show event; false when there is no first launcher to signal.
    public static bool SignalFirst(string dataFolderRoot)
    {
        AllowSetForegroundWindow(AnyProcess);
        if (!OperatingSystem.IsWindows() || !EventWaitHandle.TryOpenExisting(ShowEventPrefix + SuffixOf(dataFolderRoot), out EventWaitHandle? show))
        {
            DataFolderConnection.AppendLogLine("LauncherInstanceConnection.SignalFirst: no first launcher to signal");
            return false;
        }
        using (show)
        {
            bool set = show.Set();
            DataFolderConnection.AppendLogLine($"LauncherInstanceConnection.SignalFirst: show event {(set ? "set" : "could not be set")}");
            return set;
        }
    }

    // Brings the launcher's own window to the front (restored first when minimized); false when Windows refused the foreground (foreground lock).
    public static bool BringToFront(nint windowHandle)
    {
        if (IsIconic(windowHandle))
        {
            ShowWindow(windowHandle, RestoreCommand);
        }
        bool front = SetForegroundWindow(windowHandle);
        DataFolderConnection.AppendLogLine($"LauncherInstanceConnection.BringToFront: {(front ? "in front" : "Windows refused the foreground")}");
        return front;
    }

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(nint window);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(nint window, int command);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(nint window);

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/InstanceActions.cs)
}
