// FILE: launcher/Core/Shapes/DeployedFile.cs
// WHAT: One game file the mods own in mods/deployed.json (BUILD_PROMPT 5.4): its path, owner, the hash and size expected live, whether the user kept changed bytes, its original, and the write state.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/DeployedOwner.cs, launcher/Core/Shapes/DeployedOriginal.cs, launcher/Core/Shapes/DeployedState.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Path is game-relative with forward slashes, in the slot's spelling (paths compare with case ignored). Sha256 and Size describe the bytes expected
// live: the owner's bytes, or the live bytes the user chose to keep (Kept); a null Sha256 means the file is expected absent (a kept deletion).
// State "writing": the entry was written before a game write, with Sha256 the hash that write produces (the expected hash) and PreviousSha256 the
// hash live before it (null: absent); a restore keeps the owner's values and expects the original. PreviousSha256 is null for deployed entries.
// Unknown keys are refused on reading.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DeployedFile(
    [property: JsonPropertyName("path"), JsonPropertyOrder(1)] string Path,
    [property: JsonPropertyName("owner"), JsonPropertyOrder(2)] DeployedOwner Owner,
    [property: JsonPropertyName("sha256"), JsonPropertyOrder(3)] string? Sha256,
    [property: JsonPropertyName("size"), JsonPropertyOrder(4)] long? Size,
    [property: JsonPropertyName("kept"), JsonPropertyOrder(5)] bool Kept,
    [property: JsonPropertyName("original"), JsonPropertyOrder(6)] DeployedOriginal Original,
    [property: JsonPropertyName("state"), JsonPropertyOrder(7)] DeployedState State = DeployedState.Deployed,
    [property: JsonPropertyName("previousSha256"), JsonPropertyOrder(8), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? PreviousSha256 = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
