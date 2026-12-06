// FILE: launcher/Core/Shapes/VerifyArguments.cs
// WHAT: The --json-args of verify: an optional game folder, an optional IlPatcher program and reference helper (default: the ones in Patcher\ next to eeh-core) and an optional folder to keep the fresh DLL, its report and the patcher log in.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Path: as InstallArguments. Patcher: a full path to an IlPatcher.exe (restoration/tools/verify_build.py passes the one it just built into staging).
// Helper: a full path to the EEHOffline.dll to compare the live helper with. OutputFolder: a folder outside epic_Data where Assembly-CSharp.dll,
// patch_report.json and patcher.log are written and kept (verify_build.py passes restoration\staging); without it a work folder in the data folder
// is used and deleted. The app passes only Path. An unknown property is refused (INVALID_ARGUMENT).
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VerifyArguments(
    [property: JsonPropertyName("path")] string? Path = null,
    [property: JsonPropertyName("patcher")] string? Patcher = null,
    [property: JsonPropertyName("helper")] string? Helper = null,
    [property: JsonPropertyName("outputFolder")] string? OutputFolder = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
