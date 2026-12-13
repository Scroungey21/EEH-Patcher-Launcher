// FILE: launcher/Core/Shapes/RepositoryListing.cs
// WHAT: One repository as repo-list and repo-refresh show it (Phase 6, BUILD_PROMPT 5.4 Browse): its address, the name its index gave, when its index was last read, the mods it lists, the entries that were left out, and (repo-refresh only) why it could not be refreshed.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/RepositoryMod.cs, launcher/Core/Shapes/ModProblem.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Built by launcher/Core/Rules/RepositoryRules.cs ListingOf from the settings entry and the cache (mods/repositories/<name>.json). FetchedUtc is null and
// Mods empty while the repository was never read. Error is left out unless a refresh of this repository failed (the cached index is still shown).
public sealed record RepositoryListing(
    [property: JsonPropertyName("address"), JsonPropertyOrder(1)] string Address,
    [property: JsonPropertyName("name"), JsonPropertyOrder(2)] string? Name,
    [property: JsonPropertyName("fetchedUtc"), JsonPropertyOrder(3)] DateTimeOffset? FetchedUtc,
    [property: JsonPropertyName("mods"), JsonPropertyOrder(4)] IReadOnlyList<RepositoryMod> Mods,
    [property: JsonPropertyName("problems"), JsonPropertyOrder(5)] IReadOnlyList<string> Problems,
    [property: JsonPropertyName("error"), JsonPropertyOrder(6), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ModProblem? Error = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
