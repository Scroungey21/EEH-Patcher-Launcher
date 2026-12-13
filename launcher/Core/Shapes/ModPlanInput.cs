// FILE: launcher/Core/Shapes/ModPlanInput.cs
// WHAT: Everything the pure reconcile plan reads, gathered by the mod actions: the desired files, mods/deployed.json, whether that record was lost, the live files hashed now, the installed mods, the originals index and whether to revert every mod.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/ModDesiredFile.cs, launcher/Core/Shapes/DeployedRecord.cs, launcher/Core/Shapes/ModLiveFile.cs, launcher/Core/Shapes/InstalledMod.cs

// ===== 1. SETUP: imports, settings, connections, tools =====

namespace EEH.Core.Shapes;

// Deployed is null when the record is absent. RecordLost is true when it is absent while the store holds a mod (the record is created with the first
// install, so it was lost). Live must name every desired and deployed path, and when the record is lost also every path the installed mods and the
// originals index name; a path missing from Live is treated as unreadable. OriginalIndex is backups/mods/originals/index.json: original SHA-256 to
// the game paths it was captured from. RevertAll ignores Desired (zero mods). Never serialized.
public sealed record ModPlanInput(
    IReadOnlyList<ModDesiredFile> Desired,
    DeployedRecord? Deployed,
    bool RecordLost,
    IReadOnlyDictionary<string, ModLiveFile> Live,
    IReadOnlyList<InstalledMod> Installed,
    IReadOnlyDictionary<string, IReadOnlyList<string>> OriginalIndex,
    bool RevertAll)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
