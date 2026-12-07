// FILE: launcher/Core/Shapes/ProfileEntry.cs
// WHAT: One row of profile-list and of the Saves screen's Profiles list: the profile's id, name and creation time, whether it is the active one (its save is the live save), whether it holds a stored save slot, and how many save backups it has.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

// HasStoredSave is false for the active profile (its save is the live one) and for a profile that has never been played since it was made
// (it then starts as a first launch). BackupCount counts the folders under backups\saves\<id>\.
public sealed record ProfileEntry(
    [property: JsonPropertyName("id"), JsonPropertyOrder(1)] string Id,
    [property: JsonPropertyName("name"), JsonPropertyOrder(2)] string Name,
    [property: JsonPropertyName("created"), JsonPropertyOrder(3)] DateTimeOffset Created,
    [property: JsonPropertyName("active"), JsonPropertyOrder(4)] bool Active,
    [property: JsonPropertyName("hasStoredSave"), JsonPropertyOrder(5)] bool HasStoredSave,
    [property: JsonPropertyName("backupCount"), JsonPropertyOrder(6)] int BackupCount)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: a record only)

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
