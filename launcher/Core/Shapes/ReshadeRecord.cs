// FILE: launcher/Core/Shapes/ReshadeRecord.cs
// WHAT: <data folder>\reshade\installed.json, the launcher's record of a ReShade it installed (2026-12-13): the game folder, the ReShade version and shaders commit, when, where each download came from with the SHA-256 the launcher computed (ReShade publishes no checksums), every game file it wrote with its hash, and the backup folder of an adopted user ReShade.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/ReshadeFile.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// GameFolder is the game folder's full path (one record per data folder; another install reads as not owned). Files holds only what the launcher wrote;
// a file that was already there is never claimed. AdoptedBackup is the folder under backups\reshade-adopted\ holding the user's own files when they let
// the launcher manage their ReShade (Remove puts their DLL back from it); null for a fresh install. AdoptedDllSha256 (fix stage, 2026-12-13) is the
// SHA-256 of the user's own DLL as it was backed up: Remove refuses to put back a backup that is missing or holds other bytes, and never deletes the
// DLL instead. Unknown keys are refused (the launcher writes it).
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReshadeRecord(
    [property: JsonPropertyName("install"), JsonPropertyOrder(1)] string GameFolder,
    [property: JsonPropertyName("version"), JsonPropertyOrder(2)] string Version,
    [property: JsonPropertyName("shadersCommit"), JsonPropertyOrder(3)] string ShadersCommit,
    [property: JsonPropertyName("installedUtc"), JsonPropertyOrder(4)] DateTimeOffset InstalledUtc,
    [property: JsonPropertyName("setupAddress"), JsonPropertyOrder(5)] string SetupAddress,
    [property: JsonPropertyName("setupSha256"), JsonPropertyOrder(6)] string SetupSha256,
    [property: JsonPropertyName("shadersAddress"), JsonPropertyOrder(7)] string ShadersAddress,
    [property: JsonPropertyName("shadersSha256"), JsonPropertyOrder(8)] string ShadersSha256,
    [property: JsonPropertyName("files"), JsonPropertyOrder(9)] IReadOnlyList<ReshadeFile> Files,
    [property: JsonPropertyName("adoptedBackup"), JsonPropertyOrder(10)] string? AdoptedBackup = null,
    [property: JsonPropertyName("adoptedDllSha256"), JsonPropertyOrder(11), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AdoptedDllSha256 = null)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
