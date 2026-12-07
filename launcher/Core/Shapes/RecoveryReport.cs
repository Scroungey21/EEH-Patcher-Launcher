// FILE: launcher/Core/Shapes/RecoveryReport.cs
// WHAT: What recover prints and the Home and Saves screens read at start (BUILD_PROMPT 5.3, 6.5): whether a session sentinel is left, whether its writer is still running, the sentinel itself, the backup it names, and what this call did about it.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/SessionSentinel.cs, launcher/Core/Shapes/SaveBackupEntry.cs, launcher/Core/Shapes/RecoveryChoice.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Pending: a sentinel exists and no running operation holds the session lock (a crash: show the note). InProgress: a sentinel exists and its writer
// still holds the lock (not a crash: say an operation is running, offer nothing). Backup is the sentinel's backup as listed now (Intact false: Restore
// backup is refused with BACKUP_DAMAGED and only Keep current is offered). Resolved is the choice this call carried out (null for a report).
public sealed record RecoveryReport(
    [property: JsonPropertyName("pending"), JsonPropertyOrder(1)] bool Pending,
    [property: JsonPropertyName("inProgress"), JsonPropertyOrder(2)] bool InProgress,
    [property: JsonPropertyName("sentinel"), JsonPropertyOrder(3)] SessionSentinel? Sentinel,
    [property: JsonPropertyName("backup"), JsonPropertyOrder(4)] SaveBackupEntry? Backup,
    [property: JsonPropertyName("resolved"), JsonPropertyOrder(5)] RecoveryChoice? Resolved)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
