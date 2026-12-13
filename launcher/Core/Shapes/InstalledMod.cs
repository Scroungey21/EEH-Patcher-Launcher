// FILE: launcher/Core/Shapes/InstalledMod.cs
// WHAT: One mod in the store as the rules see it: its checked manifest and its store record (installed time and payload hashes).
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/ModManifest.cs, launcher/Core/Shapes/ModStoreRecord.cs

// ===== 1. SETUP: imports, settings, connections, tools =====

namespace EEH.Core.Shapes;

// Gathered by the mod actions from the store and handed to launcher/Core/Rules/ModOrderRules.cs and launcher/Core/Rules/ModPlanRules.cs. Never
// serialized.
public sealed record InstalledMod(ModManifest Manifest, ModStoreRecord Store)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
