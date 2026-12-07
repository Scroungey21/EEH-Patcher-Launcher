// FILE: launcher/Core/Shapes/AndroidDeviceState.cs
// WHAT: The state adb devices -l reports for an attached phone (BUILD_PROMPT 5.1 source 5): ready, waiting for the user's authorisation, offline, or another state.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// adb's own word is kept in AndroidDevice.StateText; only Ready can be imported from (Unauthorized is ADB_UNAUTHORIZED, the others ADB_DEVICE_OFFLINE).
[JsonConverter(typeof(JsonStringEnumConverter<AndroidDeviceState>))]
public enum AndroidDeviceState
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    // adb's "device": connected and authorised.
    [JsonStringEnumMemberName("ready")]
    Ready,

    // adb's "unauthorized" (and "authorizing"): the user has to accept the "Allow USB debugging?" prompt on the phone.
    [JsonStringEnumMemberName("unauthorized")]
    Unauthorized,

    // adb's "offline": reconnect the cable or restart USB debugging.
    [JsonStringEnumMemberName("offline")]
    Offline,

    // Any other word (bootloader, recovery, sideload, "no permissions", connecting, host, ...).
    [JsonStringEnumMemberName("other")]
    Other,
}
