// FILE: launcher/Core/Shapes/ModTestHooks.cs
// WHAT: The test seam of a mod run (Phase 6, critique C1): a callback told the name of each point a run reaches, so a test can throw there to stand for a crash. Never set outside tests.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====

namespace EEH.Core.Shapes;

// KillPoint is called at each named point of a run ("pending-written", "captured", "indexed", "displaced", "entry-written", "temporary-written",
// "moved", "recorded", "finished", the same with "rollback-" during a rollback); a test throws there to stand for a crash (nothing catches it).
// Moved out of ModApplyActions in the Phase 6 fix stage so the action files form no cycle.
public sealed record ModTestHooks(Action<string>? KillPoint = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
