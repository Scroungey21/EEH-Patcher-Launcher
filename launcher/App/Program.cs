// FILE: launcher/App/Program.cs
// WHAT: Entry point of the desktop launcher: builds the Avalonia application and starts it with a classic desktop lifetime.
// ROLE: Screens
// TALKS TO: launcher/App/App.axaml, launcher/App/App.axaml.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia;

namespace EEH.Launcher;

public static class Program
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // Also used by the Avalonia previewer, which looks for this exact name.
    public static AppBuilder BuildAvaloniaApp()
    {
        return AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace();
    }

    // ===== 3. RUN: what executes when this file is used =====
    [STAThread]
    public static int Main(string[] arguments)
    {
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(arguments);
    }
}
