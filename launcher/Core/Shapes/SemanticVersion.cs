// FILE: launcher/Core/Shapes/SemanticVersion.cs
// WHAT: A parsed semantic version MAJOR.MINOR.PATCH[-PRERELEASE] (semver 2.0.0 without build metadata), as launcher/Core/Rules/SemanticVersionRules.cs reads it.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====

namespace EEH.Core.Shapes;

// Numbers are at most 999,999,999. Prerelease holds the dot-separated identifiers (empty for a release). Never serialized: files keep the text.
public sealed record SemanticVersion(int Major, int Minor, int Patch, IReadOnlyList<string> Prerelease)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
