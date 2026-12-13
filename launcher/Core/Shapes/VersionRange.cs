// FILE: launcher/Core/Shapes/VersionRange.cs
// WHAT: A parsed version range (eeh-mod.json "game" and "depends" values): its text and the primitive comparisons that must all hold; none means any version.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/VersionComparator.cs

// ===== 1. SETUP: imports, settings, connections, tools =====

namespace EEH.Core.Shapes;

// Text is the range as written (shown in badges, for example "Needs Demo base ^1.2.0"). Never serialized.
public sealed record VersionRange(string Text, IReadOnlyList<VersionComparator> Comparators)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
