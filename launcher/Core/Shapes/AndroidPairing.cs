// FILE: launcher/Core/Shapes/AndroidPairing.cs
// WHAT: What AndroidPairingRules decided an Android source holds (BUILD_PROMPT 5.1.1): the base APK's manifest facts, the files of the build in stored order, and the warnings.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/AndroidManifestFacts.cs, launcher/Core/Shapes/AndroidPlannedFile.cs, launcher/Core/Shapes/AndroidWarning.cs

// ===== 1. SETUP: imports, settings, connections, tools =====

namespace EEH.Core.Shapes;

// Base names the build (package, version code and name). Files are ordered base, splits by stored name, main OBB, patch OBB. Warnings are the ones kept in
// build.json (main_obb_missing, obb_version_mismatch, obb_unreadable, files_ignored). Never serialized.
public sealed record AndroidPairing(AndroidManifestFacts Base, IReadOnlyList<AndroidPlannedFile> Files, IReadOnlyList<AndroidWarning> Warnings)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
