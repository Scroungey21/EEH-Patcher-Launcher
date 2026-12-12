// FILE: launcher/Core/Shapes/FlagCatalogue.cs
// WHAT: The switch catalogue the launcher ships next to its patcher (Patcher\flags.json, Phase 5, BUILD_PROMPT 7.7): every runtime switch key the patch and the EEHOffline helper know, in their order, and which of them are gameplay modifications.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Written by the patcher's catalogue-only mode from its own SwitchKeys / GameplaySwitchKeys (patcher/IlPatcher/Program.cs), which its --helper check
// proves equal to EEHOffline.Flags' constants. Keys are the eeh_flags.json keys in the order the launcher writes them; Gameplay is the subset Faithful
// turns off (the rest are comfort). Read through launcher/Core/Rules/FlagFileRules.cs (ParseCatalogue), which refuses an empty, duplicated or
// inconsistent catalogue.
public sealed record FlagCatalogue(
    [property: JsonPropertyName("keys"), JsonPropertyOrder(1)] IReadOnlyList<string> Keys,
    [property: JsonPropertyName("gameplay"), JsonPropertyOrder(2)] IReadOnlyList<string> Gameplay)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
