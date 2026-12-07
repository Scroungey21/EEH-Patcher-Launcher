// FILE: launcher/Core/Shapes/AndroidCandidate.cs
// WHAT: One file that may become part of an imported Android build (BUILD_PROMPT 5.1.1): where it is, its own name, its size, and what was read from it (the APK's manifest facts, the OBB's parsed name, or why its manifest could not be read).
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/AndroidManifestFacts.cs, launcher/Core/Shapes/ExpansionFileName.cs

// ===== 1. SETUP: imports, settings, connections, tools =====

namespace EEH.Core.Shapes;

// Source is a full path (a chosen file, a folder scan, a copy in the import folder) or a remote path on the phone; SourceName is the file name alone
// (used in sentences and in the source description, never a folder). An APK carries Facts, or Problem when its AndroidManifest.xml could not be read;
// an OBB carries Expansion when its name parses as main./patch.<version code>.<package>.obb. AndroidPairingRules decides from these. Never serialized.
public sealed record AndroidCandidate(
    string Source,
    string SourceName,
    long Size,
    AndroidManifestFacts? Facts = null,
    ExpansionFileName? Expansion = null,
    string? Problem = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
