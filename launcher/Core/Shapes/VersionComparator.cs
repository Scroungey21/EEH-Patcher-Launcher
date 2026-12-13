// FILE: launcher/Core/Shapes/VersionComparator.cs
// WHAT: One primitive comparison of a version range: an operator (=, <, <=, >, >=) and a full semantic version; ^, ~ and x-ranges are expanded into these.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/SemanticVersion.cs

// ===== 1. SETUP: imports, settings, connections, tools =====

namespace EEH.Core.Shapes;

// Operator is one of the constants of launcher/Core/Rules/SemanticVersionRules.cs. Never serialized.
public sealed record VersionComparator(string Operator, SemanticVersion Version)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
