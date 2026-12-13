// FILE: launcher/Core/Shapes/DisplacedEntry.cs
// WHAT: One file set aside in backups/mods/displaced/<stamp>/ (Phase 6, BUILD_PROMPT 6.2, critique M2): bytes the launcher overwrote that no other store holds (kept bytes, a damaged file redeployed, a rollback's copy), with why and who owned the path.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/DeployedOwner.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Path is game-relative; Sha256 upper-case hex of the set-aside bytes; Reason one of redeploy-over-kept, restore-over-kept, redeploy-over-damaged,
// rollback (kept only for a run's rollback, in a folder of its own that the run removes when it ends), restore or restore-over-unowned (a set-aside file
// written back moved the live bytes here; over a path no mod owns they are often the game's original). Otherwise never pruned automatically. Unknown
// keys are refused on reading.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DisplacedEntry(
    [property: JsonPropertyName("path"), JsonPropertyOrder(1)] string Path,
    [property: JsonPropertyName("sha256"), JsonPropertyOrder(2)] string Sha256,
    [property: JsonPropertyName("size"), JsonPropertyOrder(3)] long Size,
    [property: JsonPropertyName("reason"), JsonPropertyOrder(4)] string Reason,
    [property: JsonPropertyName("owner"), JsonPropertyOrder(5)] DeployedOwner? Owner = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
