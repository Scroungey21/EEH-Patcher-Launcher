// FILE: launcher/Core/Actions/InstanceActions.cs
// WHAT: The app-only Instance action group (BUILD_PROMPT 9 single instance, 5.9 return to the launcher; no CLI command): claims the launcher's single instance for its data folder, signals the first launcher from a second start, and brings the launcher's own window to the front.
// ROLE: Actions
// TALKS TO: launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/LauncherInstanceConnection.cs
// EDIT HERE: nothing to tune; the object names are in launcher/Core/Connections/LauncherInstanceConnection.cs.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;

namespace EEH.Core.Actions;

public static class InstanceActions
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The claim to keep for the whole run (showRequested runs on a background thread when a second start signals), or null when a launcher of the same
    // data folder already runs.
    public static IDisposable? ClaimSingleInstance(Action showRequested) => LauncherInstanceConnection.Claim(DataFolderConnection.Root, showRequested);

    // A second start: asks the first launcher to show its window; false when none answered.
    public static bool SignalFirstInstance() => LauncherInstanceConnection.SignalFirst(DataFolderConnection.Root);

    // The launcher's own window (its native handle) to the front; false when Windows refused (the taskbar button flashes instead).
    public static bool BringToFront(nint windowHandle) => LauncherInstanceConnection.BringToFront(windowHandle);

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/App/Program.cs and the stage)
}
