// FILE: launcher/App/Program.cs
// WHAT: Entry point of the desktop launcher: claims the single instance first (a named mutex per data folder; a second start only asks the first one to come forward and exits 0), then (fix stage, 2026-12-13) hands an update interrupted in its own folder to that update's updater and closes, else builds the Avalonia application and starts it with a classic desktop lifetime, and after it closed starts the updater for a release the automatic install staged.
// ROLE: Screens
// TALKS TO: launcher/App/App.axaml, launcher/App/App.axaml.cs, launcher/Core/Actions/InstanceActions.cs, launcher/Core/Actions/LauncherUpdateActions.cs
// EDIT HERE: the claim is held for the whole of Main (the using), so the mutex lives as long as the launcher.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia;
using Avalonia.Threading;
using EEH.Core.Actions;

namespace EEH.Launcher;

public static class Program
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // Also used by the Avalonia previewer, which looks for this exact name.
    public static AppBuilder BuildAvaloniaApp()
    {
        return AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace();
    }

    // A second start signalled: the running stage comes forward, on the UI thread (the signal arrives on a background thread).
    private static void ShowRequested()
    {
        Dispatcher.UIThread.Post(() => (Application.Current as App)?.BringStageForward());
    }

    // ===== 3. RUN: what executes when this file is used =====
    [STAThread]
    public static int Main(string[] arguments)
    {
        using IDisposable? claim = InstanceActions.ClaimSingleInstance(ShowRequested);
        if (claim is null)
        {
            InstanceActions.SignalFirstInstance();
            return 0;
        }
        // Fix stage, 2026-12-13: an update interrupted in this folder is put back by its own updater first (this start closes at once; the updater
        // starts the launcher again), and a release the automatic install staged is swapped in once this launcher has closed.
        if (LauncherUpdateActions.RecoverAtStart(LauncherUpdateActions.OwnProcessId))
        {
            return 0;
        }
        int code = BuildAvaloniaApp().StartWithClassicDesktopLifetime(arguments);
        if ((Application.Current as App)?.UpdaterStarted != true)
        {
            LauncherUpdateActions.InstallAtExit(LauncherUpdateActions.OwnProcessId);
        }
        return code;
    }
}
