// FILE: launcher/Core/Shapes/RepairArguments.cs
// WHAT: The --json-args of repair: an optional game folder, and an optional IlPatcher program and helper to deploy (default: the ones in Patcher\ next to eeh-core).
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Path: as InstallArguments. Patcher and Helper: full paths (restoration/tools/deploy.py passes restoration\staging\patcher-bin\IlPatcher.exe and
// restoration\staging\helper-bin\EEHOffline.dll, so it deploys what verify_build.py staged). The app passes only Path. Unknown keys are refused.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RepairArguments(
    [property: JsonPropertyName("path")] string? Path = null,
    [property: JsonPropertyName("patcher")] string? Patcher = null,
    [property: JsonPropertyName("helper")] string? Helper = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
