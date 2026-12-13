// FILE: launcher/Core/Shapes/ModPendingWrite.cs
// WHAT: The one game write a mod operation has under way (Phase 6, critique C1): the game path, the temporary .eeh-writing file next to it, and the original blob this step captured, if any.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Recovery deletes TemporaryPath (game-relative, forward slashes) and, when the live file proved to be that original, the blob Captured names (this
// step kept it and never wrote) or Restores names (this step writes that original back; fix stage, review finding 33), if no entry references it.
// The deployed entry written before the game write (state "writing") is the real journal. Unknown keys are refused.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ModPendingWrite(
    [property: JsonPropertyName("path"), JsonPropertyOrder(1)] string Path,
    [property: JsonPropertyName("temporaryPath"), JsonPropertyOrder(2)] string TemporaryPath,
    [property: JsonPropertyName("captured"), JsonPropertyOrder(3)] string? Captured = null,
    [property: JsonPropertyName("restores"), JsonPropertyOrder(4), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Restores = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
