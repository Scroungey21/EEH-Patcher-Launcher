// FILE: launcher/Core/Shapes/BackupFile.cs
// WHAT: One patch-owned game file as a backup holds it (Assembly-CSharp.dll or EEHOffline.dll): present or absent when the backup was taken, its size and SHA-256.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Name is the bare file name inside epic_Data/Managed. Present false means the game had no such file then (for example EEHOffline.dll after
// remove-patch): rolling back to that backup removes the live file (after backing it up). Size and Sha256 (upper-case hex) are null when absent.
public sealed record BackupFile(
    [property: JsonPropertyName("name"), JsonPropertyOrder(1)] string Name,
    [property: JsonPropertyName("present"), JsonPropertyOrder(2)] bool Present,
    [property: JsonPropertyName("size"), JsonPropertyOrder(3)] long? Size,
    [property: JsonPropertyName("sha256"), JsonPropertyOrder(4)] string? Sha256)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
