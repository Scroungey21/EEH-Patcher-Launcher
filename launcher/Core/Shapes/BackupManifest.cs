// FILE: launcher/Core/Shapes/BackupManifest.cs
// WHAT: The backup.json record inside every launcher game-file backup (<data folder>\backups\game\<id>\backup.json): when, why, for which install, and each patch-owned file's hash or absence, so a rollback can check the backup before using it.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/BackupFile.cs, launcher/Core/Shapes/PatchOperation.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Id is the folder name: the local time yyyyMMdd_HHmmss of the backup, with _2, _3 ... when two land in the same second (the same stamp form as
// deploy.py's live_<stamp>, so both kinds sort together). Reason is the operation that took it; RolledBackTo is the backup id a rollback was about to
// put back (null otherwise). InstallFolder is the game folder as detect printed it; a backup is only ever used for that install. OriginalSha256 is the
// .orig hash at backup time. Files always lists Assembly-CSharp.dll then EEHOffline.dll, each present or absent. Unknown keys are refused on reading.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record BackupManifest(
    [property: JsonPropertyName("id"), JsonPropertyOrder(1)] string Id,
    [property: JsonPropertyName("createdUtc"), JsonPropertyOrder(2)] DateTimeOffset CreatedUtc,
    [property: JsonPropertyName("reason"), JsonPropertyOrder(3)] PatchOperation Reason,
    [property: JsonPropertyName("rolledBackTo"), JsonPropertyOrder(4)] string? RolledBackTo,
    [property: JsonPropertyName("installFolder"), JsonPropertyOrder(5)] string InstallFolder,
    [property: JsonPropertyName("originalSha256"), JsonPropertyOrder(6)] string? OriginalSha256,
    [property: JsonPropertyName("files"), JsonPropertyOrder(7)] IReadOnlyList<BackupFile> Files)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
