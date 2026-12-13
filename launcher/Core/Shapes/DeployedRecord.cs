// FILE: launcher/Core/Shapes/DeployedRecord.cs
// WHAT: mods/deployed.json, the one record of what the mods own in the game folder (BUILD_PROMPT 5.4, 7.6): the install it belongs to, when and for which profile it was last applied, and the owned files.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/DeployedFile.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Created with no files at the first mod install, so a missing record while the store holds a mod means it was lost. InstallFolder is set at the
// first owned file and may change while Files is empty; another install refuses every mod write (MOD_INSTALL_MISMATCH). Files are sorted by path,
// ordinal with case ignored. Nothing is stored as "stale": stale means the reconcile plan is not empty. Unknown keys are refused on reading.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DeployedRecord(
    [property: JsonPropertyName("schema"), JsonPropertyOrder(1)] int Schema,
    [property: JsonPropertyName("installFolder"), JsonPropertyOrder(2)] string? InstallFolder,
    [property: JsonPropertyName("appliedUtc"), JsonPropertyOrder(3)] DateTimeOffset? AppliedUtc,
    [property: JsonPropertyName("profileId"), JsonPropertyOrder(4)] string? ProfileId,
    [property: JsonPropertyName("files"), JsonPropertyOrder(5)] IReadOnlyList<DeployedFile> Files)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
