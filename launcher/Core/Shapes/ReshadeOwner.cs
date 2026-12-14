// FILE: launcher/Core/Shapes/ReshadeOwner.cs
// WHAT: Who put the ReShade DLL in a game folder (the optional ReShade add-on, 2026-12-13): nobody (not installed), the launcher (its record in <data folder>\reshade\installed.json names the DLL's bytes) or the user (a d3d9.dll the launcher did not write, shown as "installed by you" and never changed unless the user chooses).
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// Decided by launcher/Core/Rules/ReshadeRules.cs OwnerOf from the DLL's hash under either name (d3d9.dll or d3d9.dll.eeh-disabled) and the record.
[JsonConverter(typeof(JsonStringEnumConverter<ReshadeOwner>))]
public enum ReshadeOwner
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    // Neither d3d9.dll nor d3d9.dll.eeh-disabled is in the game folder.
    [JsonStringEnumMemberName("none")]
    None,

    // The DLL holds the bytes the launcher's record wrote: Update and Remove may touch the files the record names.
    [JsonStringEnumMemberName("launcher")]
    Launcher,

    // A DLL the launcher did not write (or one changed since): only the on/off rename, and "Let the launcher manage ReShade" when asked.
    [JsonStringEnumMemberName("user")]
    User,
}
