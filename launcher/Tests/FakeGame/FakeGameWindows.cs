// FILE: launcher/Tests/FakeGame/FakeGameWindows.cs
// WHAT: The fake test game's two plain Win32 windows: the "EEH Fake Game Configuration" dialog with a child BUTTON "&Play!" (what restoration/tools/eeh/game.py and the launcher look for: a top-level window of the process whose title ends with "Configuration", a child whose text without "&" is "Play!", pressed with BM_CLICK), then the "EEH Fake Game" window, which quits on WM_CLOSE with the control's exit code (or ignores it), and the message loop.
// ROLE: Tests
// TALKS TO: launcher/Tests/FakeGame/FakeGameControl.cs, launcher/Tests/FakeGame/FakeGameEvents.cs
// EDIT HERE: the titles and sizes are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Runtime.InteropServices;

namespace EEH.Tests.FakeGame;

public sealed class FakeGameWindows
{
    public const string DialogTitle = "EEH Fake Game Configuration";
    public const string GameTitle = "EEH Fake Game";
    public const string PlayButtonText = "&Play!";
    private const string ClassName = "EEHFakeGameWindow";
    private const int PlayButtonId = 1;
    private const uint OverlappedWindow = 0x00CF0000;
    private const uint Visible = 0x10000000;
    private const uint Child = 0x40000000;
    private const uint DefaultPushButton = 0x00000001;
    private const uint DialogStyle = 0x00C00000 | 0x00080000;
    private const uint DestroyMessage = 0x0002;
    private const uint CloseMessage = 0x0010;
    private const uint CommandMessage = 0x0111;
    private const uint QuitRequestMessage = 0x8001;
    private const int ButtonClicked = 0;
    private const int ArrowCursor = 32512;
    private const int WindowColour = 6;

    private readonly FakeGameControl control;
    private readonly WindowProcedure procedure;
    private IntPtr dialog;
    private IntPtr game;
    private int exitCode;

    private delegate IntPtr WindowProcedure(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public FakeGameWindows(FakeGameControl control)
    {
        this.control = control;
        procedure = OnMessage;
        exitCode = control.ExitCode;
    }

    // Shows the dialog (or the game window), pumps messages until the quit message, and returns its exit code.
    public int Run()
    {
        var windowClass = new WindowClass
        {
            Size = (uint)Marshal.SizeOf<WindowClass>(), Procedure = Marshal.GetFunctionPointerForDelegate(procedure), Instance = GetModuleHandleW(null),
            Cursor = LoadCursorW(IntPtr.Zero, ArrowCursor), Background = WindowColour, ClassName = ClassName,
        };
        RegisterClassExW(ref windowClass);
        if (control.Dialog)
        {
            ShowDialog();
        }
        else
        {
            ShowGame();
        }
        while (GetMessageW(out Message message, IntPtr.Zero, 0, 0) > 0)
        {
            TranslateMessage(ref message);
            DispatchMessageW(ref message);
        }
        return exitCode;
    }

    private void ShowDialog()
    {
        dialog = CreateWindowExW(0, ClassName, DialogTitle, DialogStyle | Visible, 200, 200, 380, 200, IntPtr.Zero, IntPtr.Zero, GetModuleHandleW(null), IntPtr.Zero);
        CreateWindowExW(0, "BUTTON", PlayButtonText, Child | Visible | DefaultPushButton, 130, 90, 110, 34, dialog, PlayButtonId, GetModuleHandleW(null), IntPtr.Zero);
        FakeGameEvents.Report("dialog-shown", new Dictionary<string, object?> { ["title"] = DialogTitle });
    }

    private void ShowGame()
    {
        game = CreateWindowExW(0, ClassName, GameTitle, OverlappedWindow | Visible, 240, 240, 640, 360, IntPtr.Zero, IntPtr.Zero, GetModuleHandleW(null), IntPtr.Zero);
        FakeGameEvents.Report("game-window-shown", new Dictionary<string, object?> { ["title"] = GameTitle });
        FakeGameEvents.TouchSave(control);
        IntPtr window = game;
        if (control.ExitAfterSeconds is { } quitAfter)
        {
            FakeGameEvents.After(quitAfter, () => PostMessageW(window, QuitRequestMessage, IntPtr.Zero, IntPtr.Zero));
        }
        if (control.CrashAfterSeconds is { } crashAfter)
        {
            FakeGameEvents.After(crashAfter, () => FakeGameEvents.EndNow(control.CrashExitCode, "crash"));
        }
    }

    private IntPtr OnMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam)
    {
        bool playClicked = message == CommandMessage && window == dialog && (wParam.ToInt64() & 0xFFFF) == PlayButtonId && ((wParam.ToInt64() >> 16) & 0xFFFF) == ButtonClicked;
        if (playClicked)
        {
            FakeGameEvents.Report("play-clicked");
            IntPtr closing = dialog;
            dialog = IntPtr.Zero;
            DestroyWindow(closing);
            ShowGame();
            return IntPtr.Zero;
        }
        if (message == CloseMessage && window == game)
        {
            FakeGameEvents.Report(control.IgnoreClose ? "close-ignored" : "close-received");
            return control.IgnoreClose ? IntPtr.Zero : DestroyAndZero(window);
        }
        if (message == QuitRequestMessage && window == game)
        {
            FakeGameEvents.Report("quit-requested");
            return DestroyAndZero(window);
        }
        if (message == DestroyMessage && (window == game || window == dialog))
        {
            PostQuitMessage(exitCode);
        }
        return DefWindowProcW(window, message, wParam, lParam);
    }

    private static IntPtr DestroyAndZero(IntPtr window)
    {
        DestroyWindow(window);
        return IntPtr.Zero;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WindowClass
    {
        public uint Size;
        public uint Style;
        public IntPtr Procedure;
        public int ClassExtra;
        public int WindowExtra;
        public IntPtr Instance;
        public IntPtr Icon;
        public IntPtr Cursor;
        public IntPtr Background;
        public string? MenuName;
        public string ClassName;
        public IntPtr SmallIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Message
    {
        public IntPtr Window;
        public uint Kind;
        public IntPtr WParam;
        public IntPtr LParam;
        public uint Time;
        public int PointX;
        public int PointY;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern ushort RegisterClassExW(ref WindowClass windowClass);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateWindowExW(uint extendedStyle, string className, string title, uint style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr parameter);

    [DllImport("user32.dll")]
    private static extern IntPtr DefWindowProcW(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(IntPtr window);

    [DllImport("user32.dll")]
    private static extern void PostQuitMessage(int exitCode);

    [DllImport("user32.dll")]
    private static extern bool PostMessageW(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern int GetMessageW(out Message message, IntPtr window, uint first, uint last);

    [DllImport("user32.dll")]
    private static extern bool TranslateMessage(ref Message message);

    [DllImport("user32.dll")]
    private static extern IntPtr DispatchMessageW(ref Message message);

    [DllImport("user32.dll")]
    private static extern IntPtr LoadCursorW(IntPtr instance, int cursor);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandleW(string? module);

    // ===== 3. RUN: what executes when this file is used =====
    // (none: the fake game's entry point, FakeGameProgram, creates one and calls Run)
}
