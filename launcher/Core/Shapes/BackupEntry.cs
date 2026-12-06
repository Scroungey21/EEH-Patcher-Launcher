// FILE: launcher/Core/Shapes/BackupEntry.cs
// WHAT: One row of list-backups and of the Game files screen's Roll back list: a launcher backup or an older deploy.py live_* backup of this install, with its files and what its Assembly-CSharp.dll is.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/BackupKind.cs, launcher/Core/Shapes/PatchOperation.cs, launcher/Core/Shapes/BackupFile.cs, launcher/Core/Shapes/PatchState.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Id is what rollback takes: the launcher folder name (yyyyMMdd_HHmmss[_n]) or the deploy folder name (live_yyyyMMdd_HHmmss). Created is the local time
// read from the id (both kinds name their folder by local time). Reason is the operation that took it (Deploy for live_*). RolledBackTo comes from
// backup.json (null for deploy backups). Folder is the full path, shown and opened only. Files are hashed when listed (deploy backups have no record).
// AssemblyState says what rolling back would put in place, decided by the same rules as patch-state: Original, PatchedVerified, PatchedOutdated or Modified.
public sealed record BackupEntry(
    [property: JsonPropertyName("id"), JsonPropertyOrder(1)] string Id,
    [property: JsonPropertyName("kind"), JsonPropertyOrder(2)] BackupKind Kind,
    [property: JsonPropertyName("created"), JsonPropertyOrder(3)] DateTime Created,
    [property: JsonPropertyName("reason"), JsonPropertyOrder(4)] PatchOperation Reason,
    [property: JsonPropertyName("rolledBackTo"), JsonPropertyOrder(5)] string? RolledBackTo,
    [property: JsonPropertyName("folder"), JsonPropertyOrder(6)] string Folder,
    [property: JsonPropertyName("files"), JsonPropertyOrder(7)] IReadOnlyList<BackupFile> Files,
    [property: JsonPropertyName("assemblyState"), JsonPropertyOrder(8)] PatchState? AssemblyState)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
