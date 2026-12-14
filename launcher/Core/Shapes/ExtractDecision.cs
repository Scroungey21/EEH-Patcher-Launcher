// FILE: launcher/Core/Shapes/ExtractDecision.cs
// WHAT: What extract does with one target file: write it (nothing is there), replace it (the launcher wrote it and it is unchanged), skip it (it is there and the policy is skip) or keep it (it was changed since, or the launcher never wrote it).
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
namespace EEH.Core.Shapes;

public enum ExtractDecision
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    Write,
    Replace,
    Skip,
    Keep,
}
