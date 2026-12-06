// FILE: launcher/Core/Shapes/PatchOperationResult.cs
// WHAT: What a repair, remove-patch or rollback did to the game files: whether anything changed, the backup it wrote first, each file before and after, and the backup a rollback put back.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/PatchOperation.cs, launcher/Core/Shapes/BackupEntry.cs, launcher/Core/Shapes/FileChange.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Changed false means the game already was in the asked state: nothing was written and no backup was taken (Backup is null).
// Files lists Assembly-CSharp.dll then EEHOffline.dll. RolledBackTo is the id a rollback put back (null for repair and remove-patch).
public sealed record PatchOperationResult(
    [property: JsonPropertyName("operation"), JsonPropertyOrder(1)] PatchOperation Operation,
    [property: JsonPropertyName("changed"), JsonPropertyOrder(2)] bool Changed,
    [property: JsonPropertyName("backup"), JsonPropertyOrder(3)] BackupEntry? Backup,
    [property: JsonPropertyName("files"), JsonPropertyOrder(4)] IReadOnlyList<FileChange> Files,
    [property: JsonPropertyName("rolledBackTo"), JsonPropertyOrder(5)] string? RolledBackTo)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
