// FILE: launcher/Core/Shapes/ModListState.cs
// WHAT: Where the game folder stands against the active profile's mods (the title of the Mods Apply group): applied, stale (changes wait for the next Play), none applied, or damaged files.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Derived from the reconcile plan and mods/deployed.json, never stored (launcher/Core/Rules/ModPlanRules.cs StateOf).
[JsonConverter(typeof(JsonStringEnumConverter<ModListState>))]
public enum ModListState
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    // Mods own files and the plan is empty.
    [JsonStringEnumMemberName("applied")]
    Applied,

    // The plan has work (a profile switch, a reorder, an install or an uninstall since the last apply).
    [JsonStringEnumMemberName("stale")]
    Stale,

    // No mod owns a file and the plan is empty.
    [JsonStringEnumMemberName("none")]
    None,

    // At least one owned file was changed outside the launcher (Redeploy or Keep first).
    [JsonStringEnumMemberName("damaged")]
    Damaged,
}
