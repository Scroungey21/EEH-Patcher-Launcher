// FILE: launcher/Core/Shapes/UnityWorkspaceAuditArguments.cs
// WHAT: The existing local Unity workspace selected for a read-only inspection.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record UnityWorkspaceAuditArguments([property: JsonPropertyName("workspace")] string? Workspace = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none)
}
