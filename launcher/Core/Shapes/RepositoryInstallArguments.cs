// FILE: launcher/Core/Shapes/RepositoryInstallArguments.cs
// WHAT: The --json-args of repo-install (Phase 6, BUILD_PROMPT 5.4 Browse): the repository index address, the mod id and version its cached index lists, replace (as mod-install), confirm (false: only the source and size from the cache, no download) and the SHA-256 the user confirmed.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Unknown keys are refused (INVALID_ARGUMENT). Confirm false (the default) answers the preview and contacts nothing; the app shows it and calls again
// with confirm true and the previewed sha256, which must still be the cached index's (else REPOSITORY_NOT_FOUND, nothing downloaded).
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RepositoryInstallArguments(
    [property: JsonPropertyName("address")] string? Address = null,
    [property: JsonPropertyName("id")] string? Id = null,
    [property: JsonPropertyName("version")] string? Version = null,
    [property: JsonPropertyName("replace")] bool Replace = false,
    [property: JsonPropertyName("confirm")] bool Confirm = false,
    [property: JsonPropertyName("sha256")] string? Sha256 = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
