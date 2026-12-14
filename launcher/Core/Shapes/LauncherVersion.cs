// FILE: launcher/Core/Shapes/LauncherVersion.cs
// WHAT: One launcher version in the user's syntax <full>.<major stable>.<minor><bugfix letter> (2026-12-13, the launcher's own updates): 0.0.3, 0.0.3a, 0.1.0. Bugfix is "" or one lower-case letter.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====

namespace EEH.Core.Shapes;

// Built and compared only by launcher/Core/Rules/LauncherVersionRules.cs (0.0.3 < 0.0.3a < 0.0.3b < 0.0.4 < 0.1.0). Never serialized: the text form is.
public sealed record LauncherVersion(int Full, int Stable, int Minor, string Bugfix)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
