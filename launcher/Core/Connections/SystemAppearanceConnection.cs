// FILE: launcher/Core/Connections/SystemAppearanceConnection.cs
// WHAT: Reads the Windows "Animation effects" setting (SystemParametersInfo SPI_GETCLIENTAREAANIMATION) and "Transparency effects" (HKCU Personalize EnableTransparency).
// ROLE: Connections
// TALKS TO: launcher/Core/Shapes/SystemAppearance.cs, launcher/Core/Connections/DataFolderConnection.cs
// EDIT HERE: the registry path and the SPI constant are in SETUP; off Windows both settings read as "not reduced".

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Runtime.InteropServices;
using EEH.Core.Shapes;
using Microsoft.Win32;

namespace EEH.Core.Connections;

public static class SystemAppearanceConnection
{
    private const uint ClientAreaAnimationQuery = 0x1042;   // SPI_GETCLIENTAREAANIMATION
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string TransparencyValue = "EnableTransparency";

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    private static extern bool SystemParametersInfo(uint action, uint parameter, out bool value, uint update);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static SystemAppearance Read()
    {
        if (!OperatingSystem.IsWindows())
        {
            DataFolderConnection.AppendLogLine("SystemAppearanceConnection.Read: not Windows, nothing reduced");
            return new SystemAppearance(false, false);
        }
        bool animationsOn = !SystemParametersInfo(ClientAreaAnimationQuery, 0, out bool animate, 0) || animate;
        using RegistryKey? personalize = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
        object? transparency = personalize?.GetValue(TransparencyValue);
        bool transparencyOn = transparency is not int number || number != 0;
        DataFolderConnection.AppendLogLine(
            $"SystemAppearanceConnection.Read: animation effects {(animationsOn ? "on" : "off")}, transparency effects {(transparencyOn ? "on" : "off")}");
        return new SystemAppearance(!animationsOn, !transparencyOn);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/AppearanceActions.cs)
}
