// FILE: launcher/Core/Shapes/ModFileCheckState.cs
// WHAT: How a file the mods own reads in check-files (Phase 6, BUILD_PROMPT 5.2): the deployed bytes, other bytes (changed outside the launcher), or missing.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

[JsonConverter(typeof(JsonStringEnumConverter<ModFileCheckState>))]
public enum ModFileCheckState
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    // The live file holds the bytes deployed.json records.
    [JsonStringEnumMemberName("ok")]
    Ok,

    // The live file holds other bytes (or could not be read): counted as unexpected.
    [JsonStringEnumMemberName("damaged")]
    Damaged,

    // The file is gone.
    [JsonStringEnumMemberName("missing")]
    Missing,
}
