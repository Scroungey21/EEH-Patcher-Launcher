// FILE: launcher/Core/Shapes/ModRun.cs
// WHAT: One mod run in a game folder (Phase 6): the install folder, the game-running test re-checked before each file (critique M5), the progress sink, the test seam and the kind of operation the journal names.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/ModTestHooks.cs, launcher/Core/Shapes/ModOperationKind.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Shapes/Install.cs

// ===== 1. SETUP: imports, settings, connections, tools =====

namespace EEH.Core.Shapes;

// Built by the commands that write the game folder (mod-apply, Play, remove-patch, mod-resolve, the displaced restore, mod-record-resolve) and handed
// to the reconcile and to recovery. Never serialized. Moved out of ModReconcileActions in the Phase 6 fix stage so the action files form no cycle.
public sealed record ModRun(string Install, Func<bool> GameRunning, IProgress<ProgressLine>? Progress, ModTestHooks? Hooks, ModOperationKind Kind)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
