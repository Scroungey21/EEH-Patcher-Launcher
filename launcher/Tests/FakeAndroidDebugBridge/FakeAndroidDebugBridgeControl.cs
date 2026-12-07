// FILE: launcher/Tests/FakeAndroidDebugBridge/FakeAndroidDebugBridgeControl.cs
// WHAT: What the fake adb answers, read from fake_adb.json next to its program (a scratch adb.exe): the version line, the devices listing, the game's package paths per phone, which local scratch file stands for each remote path, optional size overrides, an OBB folder listing per phone, a delay between pulled blocks, and a command to hang on or fail. A missing file means every default (adb answers, no phone).
// ROLE: Tests
// TALKS TO: launcher/Tests/FakeAndroidDebugBridge/FakeAndroidDebugBridgeListing.cs
// EDIT HERE: every field is optional; the JSON names are the property names below.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Tests.FakeAndroidDebugBridge;

// Version: the first line of "adb version" (null prints a line that is not adb's). Devices: the lines after "List of devices attached", as adb prints
// them ("SERIAL device product:x model:Pixel_7 device:y"). Packages: per serial, the remote APK paths "pm path com.gamevil.elements" prints (empty: not
// installed). Files: remote path to the local scratch file it stands for (stat and pull read it). Sizes: remote path to the size stat reports instead
// of the real one. Listings: per serial, what "ls -1 <obb folder>" prints, its error text and exit code; without one, the names of Files under that
// folder. PullDelayMilliseconds: a pause after each 64 KiB pulled. HangOn: the first word of a command ("devices", "pull", ...) that never ends.
// FailOn: the first word of a command that prints "error: fake failure" and exits 1.
public sealed record FakeAndroidDebugBridgeControl(
    [property: JsonPropertyName("version")] string? Version = "Android Debug Bridge version 1.0.41",
    [property: JsonPropertyName("devices")] IReadOnlyList<string>? Devices = null,
    [property: JsonPropertyName("packages")] IReadOnlyDictionary<string, IReadOnlyList<string>>? Packages = null,
    [property: JsonPropertyName("files")] IReadOnlyDictionary<string, string>? Files = null,
    [property: JsonPropertyName("sizes")] IReadOnlyDictionary<string, long>? Sizes = null,
    [property: JsonPropertyName("listings")] IReadOnlyDictionary<string, FakeAndroidDebugBridgeListing>? Listings = null,
    [property: JsonPropertyName("pullDelayMilliseconds")] int PullDelayMilliseconds = 0,
    [property: JsonPropertyName("hangOn")] string? HangOn = null,
    [property: JsonPropertyName("failOn")] string? FailOn = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: read by launcher/Tests/FakeAndroidDebugBridge/FakeAndroidDebugBridgeProgram.cs)
}
