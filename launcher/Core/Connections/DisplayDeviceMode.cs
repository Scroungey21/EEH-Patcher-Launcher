// FILE: launcher/Core/Connections/DisplayDeviceMode.cs
// WHAT: Windows' DEVMODEW structure as EnumDisplaySettingsW fills it for a display device (BUILD_PROMPT 5.5 Display select): the interop layout DisplayModeConnection passes by reference; only PixelsWidth and PixelsHeight are read (the printer fields of its unions are not).
// ROLE: Connections
// TALKS TO: nothing
// EDIT HERE: the field order and sizes are Windows' (wingdi.h DEVMODEW); never reorder them.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Runtime.InteropServices;

namespace EEH.Core.Connections;

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
internal struct DisplayDeviceMode
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an interop layout only)

    // ===== 3. RUN: what executes when this file is used =====
    public const int NameLength = 32;

    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = NameLength)]
    public string DeviceName;
    public ushort SpecificationVersion;
    public ushort DriverVersion;
    public ushort Size;
    public ushort DriverExtra;
    public uint Fields;
    public int PositionX;
    public int PositionY;
    public uint DisplayOrientation;
    public uint DisplayFixedOutput;
    public short Colour;
    public short Duplex;
    public short VerticalResolution;
    public short TrueTypeOption;
    public short Collate;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = NameLength)]
    public string FormName;
    public ushort LogicalPixels;
    public uint BitsPerPixel;
    public uint PixelsWidth;
    public uint PixelsHeight;
    public uint DisplayFlags;
    public uint DisplayFrequency;
    public uint ColourMatchingMethod;
    public uint ColourMatchingIntent;
    public uint MediaType;
    public uint DitherType;
    public uint ReservedFirst;
    public uint ReservedSecond;
    public uint PanningWidth;
    public uint PanningHeight;
}