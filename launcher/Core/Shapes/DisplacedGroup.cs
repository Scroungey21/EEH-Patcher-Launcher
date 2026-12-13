// FILE: launcher/Core/Shapes/DisplacedGroup.cs
// WHAT: One folder of set-aside files as mod-list shows it (Phase 6, critique M2): its stamp and the files in it; Mods offers Restore and Remove for good per stamp.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/DisplacedEntry.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Stamp is the folder name under backups/mods/displaced ("<yyyyMMdd-HHmmss>-<8 hex>").
public sealed record DisplacedGroup(
    [property: JsonPropertyName("stamp"), JsonPropertyOrder(1)] string Stamp,
    [property: JsonPropertyName("files"), JsonPropertyOrder(2)] IReadOnlyList<DisplacedEntry> Files)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
