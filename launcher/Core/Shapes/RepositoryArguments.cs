// FILE: launcher/Core/Shapes/RepositoryArguments.cs
// WHAT: The --json-args of repo-add, repo-remove and repo-refresh (Phase 6, BUILD_PROMPT 5.4 Browse, 7.3): the repository index address (repo-refresh without one refreshes every repository the user added).
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Unknown keys are refused (INVALID_ARGUMENT). repo-add and repo-remove need the address; repo-refresh takes it or nothing.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RepositoryArguments(
    [property: JsonPropertyName("address")] string? Address = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
