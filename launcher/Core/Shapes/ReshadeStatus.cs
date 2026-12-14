// FILE: launcher/Core/Shapes/ReshadeStatus.cs
// WHAT: What reshade-status prints and the Gameplay and graphics screen shows about the optional ReShade add-on (2026-12-13): the on/off state of the game folder, who installed it, its version, the shaders commit, the newest release found, whether an update is offered, whether the daily check is on, the launcher's files that changed since it wrote them, and whether an operation was interrupted.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/ReshadeState.cs, launcher/Core/Shapes/ReshadeOwner.cs, launcher/Core/Shapes/ReshadeRelease.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Version is the record's for a launcher install and the DLL's own version resource for one installed by the user (null when it has none).
// ShadersCommit is the record's (null otherwise). Latest is reshade\latest.json (null before any check). UpdateAvailable is true only for a launcher
// install older than Latest (version or shaders). UpdateCheck is the Settings switch (on unless turned off). Changed names the launcher's files that no
// longer hold the bytes it wrote; Update and Remove leave them. Interrupted is true while reshade\operation.json is there (the next operation rolls back).
public sealed record ReshadeStatus(
    [property: JsonPropertyName("install"), JsonPropertyOrder(1)] string GameFolder,
    [property: JsonPropertyName("state"), JsonPropertyOrder(2)] ReshadeState State,
    [property: JsonPropertyName("owner"), JsonPropertyOrder(3)] ReshadeOwner Owner,
    [property: JsonPropertyName("version"), JsonPropertyOrder(4)] string? Version,
    [property: JsonPropertyName("shadersCommit"), JsonPropertyOrder(5)] string? ShadersCommit,
    [property: JsonPropertyName("latest"), JsonPropertyOrder(6)] ReshadeRelease? Latest,
    [property: JsonPropertyName("updateAvailable"), JsonPropertyOrder(7)] bool UpdateAvailable,
    [property: JsonPropertyName("updateCheck"), JsonPropertyOrder(8)] bool UpdateCheck,
    [property: JsonPropertyName("changed"), JsonPropertyOrder(9)] IReadOnlyList<string> Changed,
    [property: JsonPropertyName("interrupted"), JsonPropertyOrder(10)] bool Interrupted)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
