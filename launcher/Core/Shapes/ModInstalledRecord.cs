// FILE: launcher/Core/Shapes/ModInstalledRecord.cs
// WHAT: mods/<id>/installed.json: the one installed version of a mod id, the version every profile gets for that id (one installed version per id).
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Written last, after the version folder was renamed into place; a version folder it does not name is left over and removed. Unknown keys are refused.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ModInstalledRecord(
    [property: JsonPropertyName("version"), JsonPropertyOrder(1)] string Version)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
