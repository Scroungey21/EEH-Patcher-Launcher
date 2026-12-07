// FILE: launcher/Core/Shapes/AndroidPlannedFile.cs
// WHAT: One file the pairing chose for an imported Android build (BUILD_PROMPT 5.1.1): its role, its canonical stored name, and the candidate it comes from.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/AndroidFileRole.cs, launcher/Core/Shapes/AndroidCandidate.cs

// ===== 1. SETUP: imports, settings, connections, tools =====

namespace EEH.Core.Shapes;

// StoredName is base.apk, split_<split name>.apk, main.<version code>.<package>.obb or patch.<version code>.<package>.obb, never the source's own name.
// Never serialized.
public sealed record AndroidPlannedFile(AndroidFileRole Role, string StoredName, AndroidCandidate Candidate)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
