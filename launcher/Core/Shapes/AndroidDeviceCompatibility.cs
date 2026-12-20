// FILE: launcher/Core/Shapes/AndroidDeviceCompatibility.cs
// WHAT: A read-only comparison of the package's native ABIs and SDK requirements with one connected device.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/AndroidDevice.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

public sealed record AndroidDeviceCompatibility(
    [property: JsonPropertyName("device")] AndroidDevice Device,
    [property: JsonPropertyName("apiLevel")] int? ApiLevel,
    [property: JsonPropertyName("deviceAbis")] IReadOnlyList<string> DeviceAbis,
    [property: JsonPropertyName("matchingAbis")] IReadOnlyList<string> MatchingAbis,
    [property: JsonPropertyName("abiMatch")] bool? AbiMatch,
    [property: JsonPropertyName("problem")] string? Problem = null,
    [property: JsonPropertyName("minimumSdkMet")] bool? MinimumSdkMet = null,
    [property: JsonPropertyName("minimumInstallTargetSdk")] int? MinimumInstallTargetSdk = null,
    [property: JsonPropertyName("targetSdkPolicyMet")] bool? TargetSdkPolicyMet = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // A null result means the device, APK declaration or platform policy evidence is incomplete.

    // ===== 3. RUN: what executes when this file is used =====
    // (none)
}
