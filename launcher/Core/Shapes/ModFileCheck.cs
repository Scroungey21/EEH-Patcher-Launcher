// FILE: launcher/Core/Shapes/ModFileCheck.cs
// WHAT: One file the mods own as check-files reports it (Phase 6): its path, owner, the hash deployed.json expects, the live hash and the state.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/DeployedOwner.cs, launcher/Core/Shapes/ModFileCheckState.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Every deployed path is listed, add files outside the baseline included. Hashes are upper-case hex; ActualSha256 is null when the file is missing
// or unreadable.
public sealed record ModFileCheck(
    [property: JsonPropertyName("path"), JsonPropertyOrder(1)] string Path,
    [property: JsonPropertyName("owner"), JsonPropertyOrder(2)] DeployedOwner Owner,
    [property: JsonPropertyName("expectedSha256"), JsonPropertyOrder(3)] string? ExpectedSha256,
    [property: JsonPropertyName("actualSha256"), JsonPropertyOrder(4)] string? ActualSha256,
    [property: JsonPropertyName("state"), JsonPropertyOrder(5)] ModFileCheckState State)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
