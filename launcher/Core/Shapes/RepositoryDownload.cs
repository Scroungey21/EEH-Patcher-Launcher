// FILE: launcher/Core/Shapes/RepositoryDownload.cs
// WHAT: What a repository download is before it starts (Phase 6, BUILD_PROMPT 5.4 "source and size shown before any download"): the repository, the mod id, version and name, the download address and its host, the size and the SHA-256 the file must have.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Built from the cached index only (launcher/Core/Rules/RepositoryRules.cs DownloadOf), so showing it contacts nothing. Sha256 is upper case.
public sealed record RepositoryDownload(
    [property: JsonPropertyName("repository"), JsonPropertyOrder(1)] string Repository,
    [property: JsonPropertyName("id"), JsonPropertyOrder(2)] string Id,
    [property: JsonPropertyName("version"), JsonPropertyOrder(3)] string Version,
    [property: JsonPropertyName("name"), JsonPropertyOrder(4)] string Name,
    [property: JsonPropertyName("address"), JsonPropertyOrder(5)] string Address,
    [property: JsonPropertyName("host"), JsonPropertyOrder(6)] string Host,
    [property: JsonPropertyName("size"), JsonPropertyOrder(7)] long Size,
    [property: JsonPropertyName("sha256"), JsonPropertyOrder(8)] string Sha256)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
