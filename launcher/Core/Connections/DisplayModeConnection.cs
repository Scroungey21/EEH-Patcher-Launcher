// FILE: launcher/Core/Connections/DisplayModeConnection.cs
// WHAT: The display modes of the primary monitor (BUILD_PROMPT 5.5 Display select): every width x height EnumDisplaySettingsW reports for the primary display device, read only; empty when Windows does not answer.
// ROLE: Connections
// TALKS TO: launcher/Core/Shapes/DisplayResolution.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/DisplayDeviceMode.cs
// EDIT HERE: the mode limit is the constant in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Runtime.InteropServices;
using EEH.Core.Shapes;

namespace EEH.Core.Connections;

public static class DisplayModeConnection
{
    private const int ModeLimit = 4096;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // Every mode of the primary display (duplicates included: the rules make them distinct); one log line per call.
    public static IReadOnlyList<DisplayResolution> Modes()
    {
        var modes = new List<DisplayResolution>();
        var mode = new DisplayDeviceMode { Size = (ushort)Marshal.SizeOf<DisplayDeviceMode>() };
        for (int index = 0; index < ModeLimit && EnumDisplaySettingsW(null, index, ref mode); index++)
        {
            modes.Add(new DisplayResolution((int)mode.PixelsWidth, (int)mode.PixelsHeight));
        }
        DataFolderConnection.AppendLogLine($"DisplayModeConnection.Modes: {modes.Count} mode(s) of the primary display");
        return modes;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplaySettingsW(string? deviceName, int modeNumber, ref DisplayDeviceMode mode);

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/LaunchOptionsActions.cs)
}
