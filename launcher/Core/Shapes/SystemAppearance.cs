// FILE: launcher/Core/Shapes/SystemAppearance.cs
// WHAT: The Windows accessibility settings the launcher honours: animation effects off (reduced motion) and transparency effects off (reduced transparency).
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
namespace EEH.Core.Shapes;

public sealed record SystemAppearance(bool ReducedMotion, bool ReducedTransparency)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: the contrast preference is read by the app from Avalonia's platform settings, not by the core)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: a record only)
}
