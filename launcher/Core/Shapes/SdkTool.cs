// FILE: launcher/Core/Shapes/SdkTool.cs
// WHAT: One row of sdk-status (BUILD_PROMPT 5.6 "Unity and SDKs"): which tool, whether it was found, where, its version line and how it was found. Phase 9a reports Android platform-tools (adb) only.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/SdkToolOrigin.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Id is stable ("android-platform-tools"; phase 7 adds the Unity editor, Java + Android SDK and apktool). Found is true only when the file exists and
// "adb version" ran; Version is the first line of that output ("Android Debug Bridge version 1.0.41"). Path, Version and Origin are null when not found.
// Checking runs only "adb version", which never starts the adb server.
public sealed record SdkTool(
    [property: JsonPropertyName("id"), JsonPropertyOrder(1)] string Id,
    [property: JsonPropertyName("name"), JsonPropertyOrder(2)] string Name,
    [property: JsonPropertyName("found"), JsonPropertyOrder(3)] bool Found,
    [property: JsonPropertyName("path"), JsonPropertyOrder(4)] string? Path = null,
    [property: JsonPropertyName("version"), JsonPropertyOrder(5)] string? Version = null,
    [property: JsonPropertyName("origin"), JsonPropertyOrder(6)] SdkToolOrigin? Origin = null,
    [property: JsonPropertyName("note"), JsonPropertyOrder(7), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Note = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
