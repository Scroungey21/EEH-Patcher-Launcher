// FILE: launcher/Tests/HeadlessTestApplication.cs
// WHAT: Starts the launcher's App on Avalonia's headless platform for every [AvaloniaFact] test: no window on screen, no data folder read, no system settings read.
// ROLE: Tests
// TALKS TO: launcher/App/App.axaml, launcher/App/App.axaml.cs
// EDIT HERE: platform options (for example real Skia drawing) go in BuildAvaloniaApp.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia;
using Avalonia.Headless;
using EEH.Launcher;
using EEH.Tests;

[assembly: AvaloniaTestApplication(typeof(HeadlessTestApplication))]

namespace EEH.Tests;

public static class HeadlessTestApplication
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The App has no desktop lifetime here, so it loads its resources and styles but never opens the stage itself.
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions());

    // ===== 3. RUN: what executes when this file is used =====
    // (none: Avalonia.Headless.XUnit calls BuildAvaloniaApp once per test run)
}
