// FILE: launcher/Core/Connections/InstanceClaim.cs
// WHAT: The launcher's held single-instance claim (BUILD_PROMPT 9), what LauncherInstanceConnection.Claim returns: it owns the named mutex and the named show event, and the background thread that waits on that event and runs the app's show request each time a second start sets it; Dispose stops the thread and closes both handles.
// ROLE: Connections
// TALKS TO: nothing
// EDIT HERE: the thread's name and the join time are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
namespace EEH.Core.Connections;

internal sealed class InstanceClaim(Mutex mutex, EventWaitHandle show, Action showRequested) : IDisposable
{
    private const string ListenerName = "EEH show listener";
    private static readonly TimeSpan JoinTime = TimeSpan.FromSeconds(2);

    private readonly ManualResetEvent stopping = new(false);
    private Thread? listener;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // Starts the background thread that waits on the show event (or the stop signal).
    public void Listen()
    {
        listener = new Thread(Wait) { IsBackground = true, Name = ListenerName };
        listener.Start();
    }

    private void Wait()
    {
        while (WaitHandle.WaitAny([show, stopping]) == 0)
        {
            showRequested();
        }
    }

    public void Dispose()
    {
        stopping.Set();
        listener?.Join(JoinTime);
        show.Dispose();
        mutex.Dispose();
        stopping.Dispose();
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: made by launcher/Core/Connections/LauncherInstanceConnection.cs Claim, disposed by the app at shutdown)
}