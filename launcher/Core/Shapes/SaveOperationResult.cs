// FILE: launcher/Core/Shapes/SaveOperationResult.cs
// WHAT: What one save operation did (the "operation" member of the result data of save-backup, save-restore, save-reset, profile-switch and recover with a choice): whose save, the backup it wrote, the live save before and after, an explicit folder it exported to, and the old backups it pruned.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/SaveOperation.cs, launcher/Core/Shapes/SaveBackupEntry.cs, launcher/Core/Shapes/SaveFingerprint.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// ProfileId is the active profile at the start (for a switch, the one left). Backup is the checked backup written into the data folder (null only for a
// save-backup to an explicit folder, which writes no data-folder backup). Before and After are the live save's fingerprints (equal for save-backup).
// ExportedTo is the explicit folder of save-backup or save-reset (the restoration harness's SaveGuard folders), else null. Pruned lists the backup ids
// of that profile removed by "backups to keep" after Backup was checked.
public sealed record SaveOperationResult(
    [property: JsonPropertyName("operation"), JsonPropertyOrder(1)] SaveOperation Operation,
    [property: JsonPropertyName("profileId"), JsonPropertyOrder(2)] string ProfileId,
    [property: JsonPropertyName("backup"), JsonPropertyOrder(3)] SaveBackupEntry? Backup,
    [property: JsonPropertyName("before"), JsonPropertyOrder(4)] SaveFingerprint Before,
    [property: JsonPropertyName("after"), JsonPropertyOrder(5)] SaveFingerprint After,
    [property: JsonPropertyName("exportedTo"), JsonPropertyOrder(6)] string? ExportedTo,
    [property: JsonPropertyName("pruned"), JsonPropertyOrder(7)] IReadOnlyList<string> Pruned)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
