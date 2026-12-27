// FILE: launcher/Core/Shapes/AndroidCompatibilityReport.cs
// WHAT: The imported APK's native ABIs, declared SDK levels and checks for the connected devices.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/AndroidDeviceCompatibility.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

public sealed record AndroidCompatibilityReport(
    [property: JsonPropertyName("versionCode")] int VersionCode,
    [property: JsonPropertyName("apkAbis")] IReadOnlyList<string> ApkAbis,
    [property: JsonPropertyName("devices")] IReadOnlyList<AndroidDeviceCompatibility> Devices,
    [property: JsonPropertyName("deviceCheckProblem")] string? DeviceCheckProblem,
    [property: JsonPropertyName("minimumSdk")] int? MinimumSdk = null,
    [property: JsonPropertyName("targetSdk")] int? TargetSdk = null,
    [property: JsonPropertyName("unverifiedApkAbis"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<string>? UnverifiedApkAbis = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none)
}
