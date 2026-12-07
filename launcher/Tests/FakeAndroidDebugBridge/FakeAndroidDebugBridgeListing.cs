// FILE: launcher/Tests/FakeAndroidDebugBridge/FakeAndroidDebugBridgeListing.cs
// WHAT: One phone's answer to "adb shell ls -1 /sdcard/Android/obb/com.gamevil.elements/" in the fake adb: the printed text, the error text and the exit code (a missing folder, "Permission denied", or a plain listing).
// ROLE: Tests
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Tests.FakeAndroidDebugBridge;

public sealed record FakeAndroidDebugBridgeListing(
    [property: JsonPropertyName("output")] string Output = "",
    [property: JsonPropertyName("error")] string Error = "",
    [property: JsonPropertyName("exitCode")] int ExitCode = 0)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: read by launcher/Tests/FakeAndroidDebugBridge/FakeAndroidDebugBridgeProgram.cs)
}
