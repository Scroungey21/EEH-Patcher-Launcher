// FILE: launcher/Core/Shapes/ModStoreRecord.cs
// WHAT: mods/<id>/<version>/store.json (BUILD_PROMPT 7.6): the installed mod's id and version, when it was installed, where it came from, and every payload file with its size and SHA-256.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/ModSource.cs, launcher/Core/Shapes/ModStoreFile.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Files list exactly the manifest's files, in its order. InstalledUtc orders installed mods that no profile lists yet. Unknown keys are refused.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ModStoreRecord(
    [property: JsonPropertyName("id"), JsonPropertyOrder(1)] string Id,
    [property: JsonPropertyName("version"), JsonPropertyOrder(2)] string Version,
    [property: JsonPropertyName("installedUtc"), JsonPropertyOrder(3)] DateTimeOffset InstalledUtc,
    [property: JsonPropertyName("source"), JsonPropertyOrder(4)] ModSource Source,
    [property: JsonPropertyName("files"), JsonPropertyOrder(5)] IReadOnlyList<ModStoreFile> Files)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
