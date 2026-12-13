// FILE: launcher/Core/Shapes/ModManifest.cs
// WHAT: A checked eeh-mod.json (BUILD_PROMPT 7.2): id, name, version, the game range, platforms, kind, class, files, dependencies and declared conflicts.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/ModPlatform.cs, launcher/Core/Shapes/ModKind.cs, launcher/Core/Shapes/ModClass.cs, launcher/Core/Shapes/ModFile.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Only launcher/Core/Rules/ModManifestRules.cs builds one, from a document it walked by hand (every problem collected, duplicate and unknown keys
// refused). Version is the text of a semantic version, Game the text of a version range checked against the restoration build. Depends maps a mod id
// to a version range; Depends and Conflicts are empty when the file leaves them out.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ModManifest(
    [property: JsonPropertyName("id"), JsonPropertyOrder(1)] string Id,
    [property: JsonPropertyName("name"), JsonPropertyOrder(2)] string Name,
    [property: JsonPropertyName("version"), JsonPropertyOrder(3)] string Version,
    [property: JsonPropertyName("game"), JsonPropertyOrder(4)] string Game,
    [property: JsonPropertyName("platforms"), JsonPropertyOrder(5)] IReadOnlyList<ModPlatform> Platforms,
    [property: JsonPropertyName("kind"), JsonPropertyOrder(6)] ModKind Kind,
    [property: JsonPropertyName("class"), JsonPropertyOrder(7)] ModClass Class,
    [property: JsonPropertyName("files"), JsonPropertyOrder(8)] IReadOnlyList<ModFile> Files,
    [property: JsonPropertyName("depends"), JsonPropertyOrder(9)] IReadOnlyDictionary<string, string> Depends,
    [property: JsonPropertyName("conflicts"), JsonPropertyOrder(10)] IReadOnlyList<string> Conflicts)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
