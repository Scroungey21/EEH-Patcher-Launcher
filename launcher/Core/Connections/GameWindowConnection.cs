// FILE: launcher/Core/Connections/GameWindowConnection.cs
// WHAT: Finds the launched game's Unity 4.6 configuration dialog. Applies the profile's Windowed choice if the checkbox is present, then presses Play! with bounded messages.
// ROLE: Connections
// TALKS TO: launcher/Core/Connections/DataFolderConnection.cs
// EDIT HERE: the legacy dialog title, control labels and Win32 messages are in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Runtime.InteropServices;
using System.Text;

namespace EEH.Core.Connections;

public static class GameWindowConnection
{
    private const string TitleEnding = "Configuration";
    private const string PlayButtonText = "Play!";
    private const string WindowedButtonText = "Windowed";
    private const uint ButtonGetCheckMessage = 0x00F0;
    private const uint ButtonClickMessage = 0x00F5;
    private const uint AbortIfHung = 0x0002;
    private const uint SendTimeoutMilliseconds = 2000;
    private const int TextCapacity = 512;

    private delegate bool WindowVisitor(IntPtr window, IntPtr parameter);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static bool PressConfigurationPlay(int processId) => PressConfigurationPlay(processId, windowed: null);

    internal static bool PressConfigurationPlay(int processId, bool? windowed)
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
        IntPtr button = ButtonOf(dialog, processId, PlayButtonText);
        if (button != IntPtr.Zero && windowed is { } requested && !ApplyWindowedChoice(dialog, processId, requested))
        {
            DataFolderConnection.AppendLogLine($"GameWindowConnection.PressConfigurationPlay: process {processId}: Windowed checkbox did not confirm the profile's display mode");
            return false;
        }
        bool sent = SendButtonMessage(button, processId, ButtonClickMessage, out _);
        DataFolderConnection.AppendLogLine($"GameWindowConnection.PressConfigurationPlay: process {processId}: dialog \"{title}\", {(button == IntPtr.Zero ? "no Play! button" : sent ? "Play! pressed" : "Play! did not answer")}");
        return sent;
    }

    private static bool ApplyWindowedChoice(IntPtr dialog, int processId, bool windowed)
    {
        IntPtr checkbox = ButtonOf(dialog, processId, WindowedButtonText);
        if (checkbox == IntPtr.Zero)
        {
            return true;
        }
        // Unity's selector can override -screen-fullscreen using this checkbox when Play! is pressed.
        IntPtr desired = windowed ? new IntPtr(1) : IntPtr.Zero;
        return SendButtonMessage(checkbox, processId, ButtonGetCheckMessage, out IntPtr current)
            && (current == desired || (SendButtonMessage(checkbox, processId, ButtonClickMessage, out _)
                && SendButtonMessage(checkbox, processId, ButtonGetCheckMessage, out current) && current == desired));
    }

    private static bool SendButtonMessage(IntPtr button, int processId, uint message, out IntPtr result)
    {
        result = IntPtr.Zero;
        return button != IntPtr.Zero && OwnerOf(button) == processId
            && SendMessageTimeoutW(button, message, IntPtr.Zero, IntPtr.Zero, AbortIfHung, SendTimeoutMilliseconds, out result) != IntPtr.Zero;
    }

    private static IntPtr ButtonOf(IntPtr dialog, int processId, string label)
    {
        IntPtr button = IntPtr.Zero;
        WindowVisitor findButton = (child, _) =>
        {
            bool match = OwnerOf(child) == processId && IsButton(child)
                && string.Equals(TextOf(child).Replace("&", string.Empty, StringComparison.Ordinal).Trim(), label, StringComparison.OrdinalIgnoreCase);
            button = match ? child : button;
            return !match;
        };
        EnumChildWindows(dialog, findButton, IntPtr.Zero);
        GC.KeepAlive(findButton);
        return button;
    }

    private static bool IsButton(IntPtr window)
    {
        var name = new StringBuilder(32);
        return GetClassNameW(window, name, name.Capacity) > 0 && string.Equals(name.ToString(), "Button", StringComparison.OrdinalIgnoreCase);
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
    private static extern int GetClassNameW(IntPtr window, StringBuilder name, int capacity);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextW(IntPtr window, StringBuilder text, int capacity);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageTimeoutW(IntPtr window, uint message, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/PlayActions.cs)
}
