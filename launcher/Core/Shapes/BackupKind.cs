// FILE: launcher/Core/Shapes/BackupKind.cs
// WHAT: Where a game-file backup lives: the launcher's own store (data folder backups\game\<id>\, with a backup.json record) or an older deploy.py backup (restoration\backups\live_<stamp>\, read only).
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

[JsonConverter(typeof(JsonStringEnumConverter<BackupKind>))]
public enum BackupKind
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    // Written by repair, remove-patch or rollback into <data folder>\backups\game\<id>\ (Assembly-CSharp.dll, EEHOffline.dll when present, backup.json).
    [JsonStringEnumMemberName("launcher")]
    Launcher,

    // Written by restoration/tools/deploy.py before the handover: <install>\restoration\backups\live_<yyyyMMdd_HHmmss>\ with the two DLLs and no record.
    // Listed and rolled back to, never written, moved or pruned by the launcher.
    [JsonStringEnumMemberName("deploy")]
    Deploy,
}
