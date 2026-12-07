// FILE: launcher/Core/Shapes/ApkRecord.cs
// WHAT: The record <data folder>\android\apk.json written by apk-record (BUILD_PROMPT 5.1, ISS-012): which APK the user chose, its SHA-256 and size, and when; the Android pipeline is not built yet.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Path is the full path as chosen (the file stays where it is). Sha256 is upper-case hex like every other hash the launcher writes. A newer choice
// replaces the record. Unknown keys are refused on reading.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ApkRecord(
    [property: JsonPropertyName("path"), JsonPropertyOrder(1)] string Path,
    [property: JsonPropertyName("sha256"), JsonPropertyOrder(2)] string Sha256,
    [property: JsonPropertyName("size"), JsonPropertyOrder(3)] long Size,
    [property: JsonPropertyName("recordedUtc"), JsonPropertyOrder(4)] DateTimeOffset RecordedUtc)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
