// FILE: launcher/Core/Shapes/ModFile.cs
// WHAT: One files[] entry of eeh-mod.json (BUILD_PROMPT 7.2): the game-relative path, replace or add, and the packer's SHA-256 (required for repository mods).
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/ModFileOperation.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Path uses forward slashes and is also the ZIP entry name of the payload. Sha256 is upper-case hex once validated (either case is accepted in the
// file). Built by launcher/Core/Rules/ModManifestRules.cs from a checked document; unknown keys are refused.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ModFile(
    [property: JsonPropertyName("path"), JsonPropertyOrder(1)] string Path,
    [property: JsonPropertyName("op"), JsonPropertyOrder(2)] ModFileOperation Operation,
    [property: JsonPropertyName("sha256"), JsonPropertyOrder(3), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Sha256 = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
