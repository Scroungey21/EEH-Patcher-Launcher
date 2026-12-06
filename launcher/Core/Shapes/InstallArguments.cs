// FILE: launcher/Core/Shapes/InstallArguments.cs
// WHAT: The --json-args of the install and patch commands (detect, check-files, patch-state): an optional game folder; without it the action detects the install itself.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// An unknown JSON property is refused (INVALID_ARGUMENT), so a typo such as "pathh" never turns into an auto-detect of another install. {"path": null} is the same as no path.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record InstallArguments(
    [property: JsonPropertyName("path")] string? Path = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
