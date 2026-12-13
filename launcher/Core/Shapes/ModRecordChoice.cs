// FILE: launcher/Core/Shapes/ModRecordChoice.cs
// WHAT: The way out of a mods record that does not fit (Phase 6, critique C2, decision H7): adopt it for this folder, set it aside and start empty, or rebuild a lost one from the originals index.
// ROLE: Shapes
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

[JsonConverter(typeof(JsonStringEnumConverter<ModRecordChoice>))]
public enum ModRecordChoice
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // (none: an enum has no functions)

    // ===== 3. RUN: what executes when this file is used =====
    // Allowed when every entry's live file in this folder holds its entry's bytes or its original: installFolder is rewritten.
    [JsonStringEnumMemberName("adopt")]
    Adopt,

    // deployed.json moves to backups/mods/records/<stamp>/ (never pruned, the originals kept) and an empty record starts.
    [JsonStringEnumMemberName("set-aside")]
    SetAside,

    // A lost deployed.json is rebuilt from backups/mods/originals/index.json and the live hashes (critique C1 point 4).
    [JsonStringEnumMemberName("rebuild")]
    Rebuild,
}
