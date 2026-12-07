// FILE: launcher/Core/Connections/GameWindowConnection.cs
// WHAT: The game's windows (BUILD_PROMPT 5.1, ISS-009): finds the Unity 4.6 configuration dialog of the process the launcher started (a top-level window of that process id whose title ends with "Configuration") and presses its "Play!" button (the child whose text without "&" is "Play!") with BM_CLICK. The C# copy of restoration/tools/eeh/game.py dismiss_config_dialog (known duplication, launcher/DECISIONS.md 2026-12-07): same recipe, but SendMessageTimeout with SMTO_ABORTIFHUNG so a hung dialog cannot hang the launcher.
// ROLE: Connections
// TALKS TO: launcher/Core/Connections/DataFolderConnection.cs
// EDIT HERE: the title ending, the button text and the message numbers are the constants in SETUP (keep them equal to game.py's).

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Runtime.InteropServices;
using System.Text;

namespace EEH.Core.Connections;

public static class GameWindowConnection
{
    private const string TitleEnding = "Configuration";
    private const string PlayButtonText = "Play!";
    private const uint ButtonClickMessage = 0x00F5;
    private const uint AbortIfHung = 0x0002;
    private const uint SendTimeoutMilliseconds = 2000;
    private const int TextCapacity = 512;

    private delegate bool WindowVisitor(IntPtr window, IntPtr parameter);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // Presses "Play!" on the configuration dialog of processId; true when the click was sent. One log line when a dialog was found.
    public static bool PressConfigurationPlay(int processId)
    {
        IntPtr dialog = IntPtr.Zero;
        WindowVisitor findDialog = (window, _) =>
        {
            bool match = OwnerOf(window) == processId && TextOf(window).EndsWith(TitleEnding, StringComparison.Ordinal);
            dialog = match ? window : dialog;
            return !match;
        };
        EnumWindows(findDialog, IntPtr.Zero);
        GC.KeepAlive(findDialog);
        if (dialog == IntPtr.Zero)
        {
            return false;
        }
        string title = TextOf(dialog);    // read before BM_CLICK, which closes the dialog
        IntPtr button = PlayButtonOf(dialog);
        bool sent = button != IntPtr.Zero && SendMessageTimeoutW(button, ButtonClickMessage, IntPtr.Zero, IntPtr.Zero, AbortIfHung, SendTimeoutMilliseconds, out _) != IntPtr.Zero;
        DataFolderConnection.AppendLogLine($"GameWindowConnection.PressConfigurationPlay: process {processId}: dialog \"{title}\", {(button == IntPtr.Zero ? "no Play! button" : sent ? "Play! pressed" : "Play! did not answer")}");
        return sent;
    }

    // The dialog's child whose text without "&" is "Play!", or zero.
    private static IntPtr PlayButtonOf(IntPtr dialog)
    {
        IntPtr button = IntPtr.Zero;
        WindowVisitor findButton = (child, _) =>
        {
            bool match = TextOf(child).Replace("&", string.Empty, StringComparison.Ordinal) == PlayButtonText;
            button = match ? child : button;
            return !match;
        };
        EnumChildWindows(dialog, findButton, IntPtr.Zero);
        GC.KeepAlive(findButton);
        return button;
    }

    private static int OwnerOf(IntPtr window)
    {
        GetWindowThreadProcessId(window, out int owner);
        return owner;
    }

    private static string TextOf(IntPtr window)
    {
        var text = new StringBuilder(TextCapacity);
        int length = GetWindowTextW(window, text, text.Capacity);
        return length > 0 ? text.ToString(0, length) : string.Empty;
    }

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(WindowVisitor visitor, IntPtr parameter);

    [DllImport("user32.dll")]
    private static extern bool EnumChildWindows(IntPtr parent, WindowVisitor visitor, IntPtr parameter);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out int processId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextW(IntPtr window, StringBuilder text, int capacity);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageTimeoutW(IntPtr window, uint message, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/PlayActions.cs)
}
