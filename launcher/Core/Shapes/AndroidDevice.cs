// FILE: launcher/Core/Shapes/AndroidDevice.cs
// WHAT: One phone listed by adb devices -l (BUILD_PROMPT 5.1 source 5): its serial, its state and adb's own word for it, and the model, product and device names adb gives for a ready phone.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/AndroidDeviceState.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// From a line like "R58M12ABCDE  device usb:1-1 product:beyond1ltexx model:SM_G973F device:beyond1 transport_id:3". Model keeps adb's underscores
// (the app shows them as spaces). An unauthorized or offline line has no model, product or device: those are null. The serial is shown and
// passed back to android-import; it is never written into build.json (the model is).
public sealed record AndroidDevice(
    [property: JsonPropertyName("serial"), JsonPropertyOrder(1)] string Serial,
    [property: JsonPropertyName("state"), JsonPropertyOrder(2)] AndroidDeviceState State,
    [property: JsonPropertyName("stateText"), JsonPropertyOrder(3)] string StateText,
    [property: JsonPropertyName("model"), JsonPropertyOrder(4)] string? Model = null,
    [property: JsonPropertyName("product"), JsonPropertyOrder(5)] string? Product = null,
    [property: JsonPropertyName("device"), JsonPropertyOrder(6)] string? Device = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
