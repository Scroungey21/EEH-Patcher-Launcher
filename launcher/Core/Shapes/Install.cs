// FILE: launcher/Core/Shapes/Install.cs
// WHAT: A detected game install (BUILD_PROMPT 5.2): the folder holding epic.exe and epic_Data, how it was found, the engine version read from the data files, and where the restoration evidence lives.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/InstallSource.cs
// EDIT HERE: the JSON names are the detect command's "install" object (BUILD_PROMPT 7.1); change them only together with the plan's CLI shapes and the tests.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// EngineVersion is null when the mainData header cannot be read; ExecutableBits is 32, 64 or null (unknown PE machine).
// RestorationFolder is <Folder>\restoration when it exists (the baseline, deploy backups and verify runs), otherwise null.
public sealed record Install(
    [property: JsonPropertyName("folder"), JsonPropertyOrder(1)] string Folder,
    [property: JsonPropertyName("source"), JsonPropertyOrder(2)] InstallSource Source,
    [property: JsonPropertyName("engineVersion"), JsonPropertyOrder(3)] string? EngineVersion,
    [property: JsonPropertyName("executableBits"), JsonPropertyOrder(4)] int? ExecutableBits,
    [property: JsonPropertyName("restorationFolder"), JsonPropertyOrder(5)] string? RestorationFolder)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
