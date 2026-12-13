// FILE: launcher/App/MainWindowFrame.cs
// WHAT: The frameless window's own frame, split out of launcher/App/MainWindow.axaml.cs so that file stays under the size cap (critique L8): Minimize, Maximize (Restore while maximised) and the close button, dragging the window by the empty top bar, a double-click on it maximising or restoring, and a maximised window keeping the stage inside the screen with the Maximize button's icon and name current.
// ROLE: Screens
// TALKS TO: launcher/App/MainWindow.axaml, launcher/App/MainWindow.axaml.cs
// EDIT HERE: the top bar's drag and double-click are OnTopBarPressed; the maximised margin and icon are FitToWindowState.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace EEH.Launcher;

public static class MainWindowFrame
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static void Wire(MainWindow stage)
    {
        stage.MinimizeButton.Click += (_, _) => stage.WindowState = WindowState.Minimized;
        stage.MaximizeButton.Click += (_, _) => ToggleMaximized(stage);
        stage.QuitButton.Click += (_, _) => stage.Close();
        stage.TopBar.PointerPressed += (_, arguments) => OnTopBarPressed(stage, arguments);
    }

    // A maximised frameless window reaches past the screen by the system's frame (OffScreenMargin); the stage stays inside the screen,
    // and the Maximize button turns into Restore.
    public static void FitToWindowState(MainWindow stage)
    {
        bool maximized = stage.WindowState == WindowState.Maximized;
        stage.Stage.Margin = maximized ? stage.OffScreenMargin : default;
        stage.MaximizeGlyph.Data = stage.FindResource(maximized ? "IconRestore" : "IconMaximize") as Geometry;
        AutomationProperties.SetName(stage.MaximizeButton, maximized ? "Restore" : "Maximize");
    }

    private static void ToggleMaximized(MainWindow stage) =>
        stage.WindowState = stage.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private static void OnTopBarPressed(MainWindow stage, PointerPressedEventArgs arguments)
    {
        bool onEmptyBar = ReferenceEquals(arguments.Source, stage.TopBar);
        if (!onEmptyBar || !arguments.GetCurrentPoint(stage).Properties.IsLeftButtonPressed)
        {
            return;
        }
        if (arguments.ClickCount == 2)
        {
            ToggleMaximized(stage);
            return;
        }
        stage.BeginMoveDrag(arguments);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: launcher/App/MainWindow.axaml.cs calls Wire once and FitToWindowState when the window state or its frame changes)
}
