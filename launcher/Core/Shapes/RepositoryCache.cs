// FILE: launcher/Core/Shapes/RepositoryCache.cs
// WHAT: mods/repositories/<first 32 hex of SHA-256(UPPER(address))>.json: the last index read from one repository and when, so Browse can show it without any network.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/RepositoryIndex.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// The file name comes from launcher/Core/Rules/RepositoryRules.cs CacheNameOf. Unknown keys are refused (the launcher writes it).
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RepositoryCache(
    [property: JsonPropertyName("address"), JsonPropertyOrder(1)] string Address,
    [property: JsonPropertyName("fetchedUtc"), JsonPropertyOrder(2)] DateTimeOffset FetchedUtc,
    [property: JsonPropertyName("index"), JsonPropertyOrder(3)] RepositoryIndex Index)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
