// FILE: launcher/Core/Shapes/FileChange.cs
// WHAT: One patch-owned game file before and after a repair, remove-patch or rollback (deploy.py prints the same pair as "name: before -> after").
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Name is the bare file name in epic_Data/Managed. A null hash means the file was absent (before) or removed (after). Equal hashes mean unchanged.
public sealed record FileChange(
    [property: JsonPropertyName("name"), JsonPropertyOrder(1)] string Name,
    [property: JsonPropertyName("beforeSha256"), JsonPropertyOrder(2)] string? BeforeSha256,
    [property: JsonPropertyName("afterSha256"), JsonPropertyOrder(3)] string? AfterSha256)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
